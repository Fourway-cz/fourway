using Fourway.Core.Infrastructure.Database;
using Fourway.Core.Infrastructure.Endpoints;
using Fourway.Core.Infrastructure.OpenApi;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Email;
using Fourway.Core.Infrastructure.Realtime;
using Fourway.Core.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddApiKeyProtection(builder.Configuration);
builder.Services.AddAuthenticationServices(builder.Configuration, builder.Environment);
builder.Services.AddEmailDelivery(builder.Configuration, builder.Environment);
builder.Services.AddJourneyServices();
builder.Services.AddRealtimeVehicleServices(builder.Configuration);
builder.Services.AddEndpointServices();
builder.Services.AddOpenApiDocumentation();

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

await app.InitializeDatabaseAsync();

app.UseRouting();
app.UseApiKeyProtection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AntiforgeryValidationMiddleware>();
app.UseEndpointPipeline();
app.UseOpenApiDocumentation();

app.Run();
