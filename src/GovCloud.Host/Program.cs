using GovCloud.Host;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGovCloudProblemDetails();

var app = builder.Build();

app.UseGovCloudProblemDetails();
app.MapSampleValidationEndpoint();

app.Run();

public partial class Program;
