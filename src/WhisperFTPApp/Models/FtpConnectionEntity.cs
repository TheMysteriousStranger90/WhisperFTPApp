using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WhisperFTPApp.Constants;

namespace WhisperFTPApp.Models;

public class FtpConnectionEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public required string Name { get; set; }

    [Required]
    public required string Address { get; set; }

    [Required]
    public required string Username { get; set; }

    [Required]
    public required string Password { get; set; }

    public DateTime LastUsed { get; set; }

    // Connection options, so a saved connection reconnects the way it first connected.
    public int Port { get; set; } = AppConstants.DefaultFtpPort;

    public bool EnableSsl { get; set; } = true;

    public bool UsePassive { get; set; } = true;

    public bool AllowInvalidCertificates { get; set; }
}
