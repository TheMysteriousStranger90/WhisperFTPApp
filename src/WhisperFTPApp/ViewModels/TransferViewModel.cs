using FluentFTP.Exceptions;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.Configurations;
using WhisperFTPApp.Events;
using WhisperFTPApp.Helpers;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Models.Transfer;
using WhisperFTPApp.Services;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.ViewModels;

/// <summary>
/// Uploads, downloads and deletes. A transfer is planned first (every folder walked into a flat list of files),
/// then run file by file: each file succeeds, fails or is skipped on its own, and the overall progress is
/// measured in bytes. Cancelling stops after the current file's transfer is aborted.
/// </summary>
public sealed class TransferViewModel(
    IFtpService ftpService,
    Func<FtpConfiguration> configurationFactory,
    IStatusService statusService,
    ILocalizer localizer)
    : ReactiveObject
{
    private bool _isTransferring;
    private double _overallProgress;
    private double _currentFileProgress;

    public bool IsTransferring
    {
        get => _isTransferring;
        set => this.RaiseAndSetIfChanged(ref _isTransferring, value);
    }

    /// <summary>0–100 over all files of the running transfer, weighted by size.</summary>
    public double OverallProgress
    {
        get => _overallProgress;
        set => this.RaiseAndSetIfChanged(ref _overallProgress, value);
    }

    /// <summary>0–100 for the file being transferred right now.</summary>
    public double CurrentFileProgress
    {
        get => _currentFileProgress;
        set => this.RaiseAndSetIfChanged(ref _currentFileProgress, value);
    }

    public async Task<TransferResult> UploadAsync(TransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await RunTransferAsync("Upload", async (result, token) =>
        {
            var configuration = configurationFactory();
            ReportStatus(localizer.GetString("StatusPreparingUpload"));

            var plan = await Task.Run(
                () => TransferPlanner.PlanUpload(request.Items, request.TargetDirectory, token), token);
            AddPlanningFailures(plan, result);

            foreach (var directory in plan.Directories)
            {
                await CreateRemoteDirectoryAsync(configuration, directory, token);
            }

            await TransferFilesAsync(plan, result, "StatusUploadFile", async (entry, progress, ct) =>
            {
                // Like before: a file the user selected directly is not overwritten on the server.
                if (entry.IsSelectedItem && await ftpService.FileExistsAsync(configuration, entry.Target, ct))
                {
                    ReportStatus(localizer.Format("StatusSkipExistsOnServer", entry.DisplayName));
                    return false;
                }

                await ftpService.UploadFileAsync(configuration, entry.Source, entry.Target, progress, ct);
                return true;
            }, token);
        }, cancellationToken);
    }

    public async Task<TransferResult> DownloadAsync(TransferRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await RunTransferAsync("Download", async (result, token) =>
        {
            var configuration = configurationFactory();
            ReportStatus(localizer.GetString("StatusPreparingDownload"));

            var plan = await TransferPlanner.PlanDownloadAsync(ftpService, configuration, request.Items,
                request.TargetDirectory, token);
            AddPlanningFailures(plan, result);

            await Task.Run(() =>
            {
                foreach (var directory in plan.Directories)
                {
                    Directory.CreateDirectory(directory);
                }
            }, token);

            await TransferFilesAsync(plan, result, "StatusDownloadFile", async (entry, progress, ct) =>
            {
                // Like before: a file the user selected directly does not overwrite an existing local file.
                if (entry.IsSelectedItem && File.Exists(entry.Target))
                {
                    ReportStatus(localizer.Format("StatusSkipExistsLocally", entry.DisplayName));
                    return false;
                }

                await ftpService.DownloadFileAsync(configuration, entry.Source, entry.Target, progress, ct);
                return true;
            }, token);
        }, cancellationToken);
    }

    public async Task<DeleteResult> DeleteAsync(DeleteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IsTransferring = true;
        var result = new DeleteResult();

        try
        {
            var configuration = configurationFactory();

            ReportStatus(localizer.Format("StatusDeletingCount", request.Items.Count));
            StaticFileLogger.LogInformation($"Attempting to delete {request.Items.Count} items");

            foreach (var item in request.Items)
            {
                try
                {
                    ReportStatus(localizer.Format("StatusDeletingItem", item.Name));

                    if (item.IsDirectory)
                    {
                        await ftpService.DeleteDirectoryAsync(configuration, item.FullPath, cancellationToken);
                    }
                    else
                    {
                        await ftpService.DeleteFileAsync(configuration, item.FullPath, cancellationToken);
                    }

                    result.SuccessCount++;
                    StaticFileLogger.LogInformation($"Successfully deleted: {item.Name}");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (FtpCommandException ex)
                {
                    HandleFluentFtpException(ex, item.Name, result);
                }
                catch (Exception ex)
                {
                    StaticFileLogger.LogError($"Failed to delete {item.Name}: {ex.Message}");
                    result.FailCount++;
                    result.FailedItems.Add(item.Name);
                    ReportStatus(localizer.Format("StatusDeleteItemError", item.Name, ex.Message));
                }
            }

            ReportStatus(result.SuccessCount > 0
                ? localizer.Format("StatusDeleteComplete", result.SuccessCount, result.FailCount)
                : localizer.GetString("StatusDeleteFailed"));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ReportStatus(localizer.GetString("TransferCancelled"));
            StaticFileLogger.LogInformation("Delete cancelled by user");
        }
        catch (Exception ex)
        {
            ReportStatus(localizer.Format("StatusDeleteOperationFailed", ex.Message));
            StaticFileLogger.LogError($"Delete operation failed: {ex.Message}");
        }
        finally
        {
            IsTransferring = false;
        }

        return result;
    }

    private async Task<TransferResult> RunTransferAsync(string operation,
        Func<TransferResult, CancellationToken, Task> run, CancellationToken cancellationToken)
    {
        IsTransferring = true;
        OverallProgress = 0;
        CurrentFileProgress = 0;
        StaticFileLogger.LogInformation($"Starting operation: {operation}");

        var result = new TransferResult();
        try
        {
            await run(result, cancellationToken);

            // Keys per operation: StatusUploadComplete / StatusDownloadComplete, ...Finished, ...Failed.
            ReportStatus(result.FailCount == 0 && result.SuccessCount + result.SkippedCount > 0
                ? localizer.Format($"Status{operation}Complete", result.SuccessCount, result.SkippedCount)
                : localizer.Format($"Status{operation}Finished", result.SuccessCount, result.FailCount,
                    result.SkippedCount, FormatFailedItems(result)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ReportStatus(localizer.GetString("TransferCancelled"));
            StaticFileLogger.LogInformation($"{operation} cancelled by user after {result.SuccessCount} file(s)");
        }
        catch (Exception ex)
        {
            ReportStatus(localizer.Format($"Status{operation}Failed", ex.Message));
            StaticFileLogger.LogError($"{operation} failed: {ex.Message}");
        }
        finally
        {
            IsTransferring = false;
            OverallProgress = 0;
            CurrentFileProgress = 0;
        }

        return result;
    }

    // Each file stands on its own: a failure is recorded with its path and the transfer moves on.
    // Only cancellation stops the whole transfer.
    private async Task TransferFilesAsync(TransferPlan plan, TransferResult result, string fileStatusKey,
        Func<TransferEntry, IProgress<double>, CancellationToken, Task<bool>> transferFile,
        CancellationToken cancellationToken)
    {
        var totalBytes = plan.TotalBytes;
        var totalFiles = plan.Files.Count;
        long doneBytes = 0;

        for (var index = 0; index < totalFiles; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var entry = plan.Files[index];
            var bytesBefore = doneBytes;
            var filesBefore = index;
            CurrentFileProgress = 0;
            ReportStatus(localizer.Format(fileStatusKey, entry.DisplayName, index + 1, totalFiles));

            var fileProgress = new Progress<double>(percent =>
            {
                var fraction = Math.Clamp(percent, 0, 100) / 100;
                CurrentFileProgress = fraction * 100;
                OverallProgress = CalculateOverall(bytesBefore + (long)(entry.Size * fraction), filesBefore + fraction,
                    totalBytes, totalFiles);
            });

            try
            {
                if (await transferFile(entry, fileProgress, cancellationToken))
                {
                    result.SuccessCount++;
                }
                else
                {
                    result.SkippedCount++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                StaticFileLogger.LogError($"Failed to transfer {entry.DisplayName}: {ex.Message}");
                result.FailCount++;
                result.FailedItems.Add(entry.DisplayName);
            }

            doneBytes += entry.Size;
            OverallProgress = CalculateOverall(doneBytes, index + 1, totalBytes, totalFiles);
        }
    }

    // By bytes when sizes are known; by file count when the server reported none.
    internal static double CalculateOverall(long doneBytes, double doneFiles, long totalBytes, int totalFiles)
    {
        if (totalBytes > 0)
        {
            return Math.Clamp(doneBytes * 100.0 / totalBytes, 0, 100);
        }

        return totalFiles > 0 ? Math.Clamp(doneFiles * 100.0 / totalFiles, 0, 100) : 0;
    }

    private async Task CreateRemoteDirectoryAsync(FtpConfiguration configuration, string directory,
        CancellationToken cancellationToken)
    {
        try
        {
            await ftpService.CreateDirectoryAsync(configuration, directory, cancellationToken);
        }
        catch (FtpCommandException ex)
        {
            // Usually "550: already exists". If it is really denied, the uploads into it fail and are reported.
            StaticFileLogger.LogInformation($"Could not create {directory} ({ex.CompletionCode}); continuing");
        }
    }

    private static void AddPlanningFailures(TransferPlan plan, TransferResult result)
    {
        foreach (var failure in plan.Failures)
        {
            StaticFileLogger.LogError($"Cannot read {failure.DisplayName}: {failure.Reason}");
            result.FailCount++;
            result.FailedItems.Add(failure.DisplayName);
        }
    }

    private static string FormatFailedItems(TransferResult result)
    {
        if (result.FailedItems.Count == 0)
        {
            return string.Empty;
        }

        var more = result.FailedItems.Count > 3 ? ", ..." : string.Empty;
        return $" ({string.Join(", ", result.FailedItems.Take(3))}{more})";
    }

    private void ReportStatus(string message) => statusService.Report(message);

    private void HandleFluentFtpException(FtpCommandException ex, string itemName, DeleteResult result)
    {
        var code = ex.CompletionCode;
        var reason = code switch
        {
            "550" or "553" or "450" or "451" or "502" => localizer.GetString($"FtpReason{code}"),
            _ => localizer.Format("FtpReasonOther", code, ex.Message)
        };

        StaticFileLogger.LogWarning($"FTP delete denied for '{itemName}': {code} - {ex.Message}");
        ReportStatus(localizer.Format("StatusCannotDelete", itemName, reason));

        result.FailCount++;
        result.FailedItems.Add(itemName);
    }
}
