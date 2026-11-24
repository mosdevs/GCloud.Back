using GovCloud.Host;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGovCloudProblemDetails();
builder.Services.AddGovCloudOpenApi();
builder.Services.AddGovCloudHealthChecks();
builder.Services.AddGovCloudMessaging(builder.Configuration);

var app = builder.Build();

app.UseGovCloudProblemDetails();
app.UseGovCloudRequestTrace();
app.MapGovCloudOpenApi();
app.MapGovCloudHealthChecks();
app.MapSampleValidationEndpoint();

app.Run();

public partial class Program;
