using Microsoft.Extensions.Options;

namespace Fourway.Core.Infrastructure.Email;

public static class EmailDeliveryExtensions
{
    public static IServiceCollection AddEmailDelivery(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .Validate(options => options.IsValid(environment.IsDevelopment()),
                "Email:Smtp must specify a valid sender, host, port, paired credentials, and secure transport outside development.")
            .ValidateOnStart();

        services.AddTransient<IEmailSender, SmtpEmailSender>();
        return services;
    }
}
