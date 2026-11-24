using GovCloud.Host;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGovCloudProblemDetails();
builder.Services.AddGovCloudOpenApi();
builder.Services.AddGovCloudHealthChecks();

var app = builder.Build();

app.UseGovCloudProblemDetails();
app.MapGovCloudOpenApi();
app.MapGovCloudHealthChecks();
app.MapSampleValidationEndpoint();

app.Run();

public partial class Program;
