using GovCloud.Host;
using GovCloud.Modules.Audit.Infrastructure;
using GovCloud.Modules.Coding.Infrastructure;
using GovCloud.Modules.Identity.Infrastructure;
using GovCloud.SharedKernel.Classification;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGovCloudProblemDetails();
builder.Services.AddGovCloudOpenApi();
builder.Services.AddGovCloudHealthChecks();
builder.Services.AddGovCloudMessaging(builder.Configuration);
builder.Services.AddAuditModule(builder.Configuration);
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddCodingModule(builder.Configuration);
builder.Services.AddGovCloudAuthentication(builder.Configuration);
// After the default providers from CreateBuilder, and after modules that add their own.
builder.Logging.AddSensitiveFinancialFieldRedaction();

var app = builder.Build();

app.UseGovCloudProblemDetails();
app.UseGovCloudRequestTrace();
app.UseGovCloudAuthentication();
app.MapGovCloudOpenApi();
app.MapGovCloudHealthChecks();
app.MapSampleValidationEndpoint();
app.MapAuthProbeEndpoint(builder.Configuration);
app.MapCodingEndpoints();

app.Run();

public partial class Program;
