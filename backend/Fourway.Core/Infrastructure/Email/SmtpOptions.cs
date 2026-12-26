using System.Net.Mail;
using MailKit.Security;

namespace Fourway.Core.Infrastructure.Email;

public sealed class SmtpOptions
{
    public const string SectionName = "Email:Smtp";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "Fourway";
    public string? Username { get; set; }
    public string? Password { get; set; }
    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.StartTls;

    public bool IsValid(bool isDevelopment)
    {
        var hasUsername = !string.IsNullOrWhiteSpace(Username);
        var hasPassword = !string.IsNullOrWhiteSpace(Password);
        var requiresTls = Security is SecureSocketOptions.StartTls or SecureSocketOptions.SslOnConnect;

        return !string.IsNullOrWhiteSpace(Host)
            && Port is > 0 and <= 65535
            && MailAddress.TryCreate(FromAddress, out _)
            && !string.IsNullOrWhiteSpace(FromName)
            && hasUsername == hasPassword
            && Enum.IsDefined(Security)
            && (requiresTls || (isDevelopment && Security == SecureSocketOptions.None));
    }
}
