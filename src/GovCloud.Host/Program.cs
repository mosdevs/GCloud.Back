using GovCloud.Host;
using GovCloud.Modules.Identity.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGovCloudProblemDetails();
builder.Services.AddGovCloudOpenApi();
builder.Services.AddGovCloudHealthChecks();
builder.Services.AddGovCloudMessaging(builder.Configuration);
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddGovCloudAuthentication(builder.Configuration);

var app = builder.Build();

app.UseGovCloudProblemDetails();
app.UseGovCloudRequestTrace();
app.UseGovCloudAuthentication();
app.MapGovCloudOpenApi();
app.MapGovCloudHealthChecks();
app.MapSampleValidationEndpoint();
app.MapAuthProbeEndpoint(builder.Configuration);

app.Run();

public partial class Program;
