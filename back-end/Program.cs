using AdsApi.Endpoints;
using AdsApi.Infrastructure.KeyVault;
using AdsApi.Infrastructure.Logging;
using AdsApi.Middleware;
using AdsApi.Repositories;
using AdsApi.Services;
using AdsApi.Validation;
using FluentValidation;
using MicroElements.Swashbuckle.FluentValidation.AspNetCore;
using System.Reflection;

var builder = WebApplication.CreateBuilder(args);


// Logging (Serilog + sampling)
builder.AddStructuredLogging();
builder.AddKeyVaultOptions();

//builder.Logging
//.AddApplicationInsights(
//telemetry => telemetry.ConnectionString =
//builder
//.Configuration["Azure:ApplicationInsights:ConnectionString"],
//loggerOptions => { });


// Swagger / OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
	options.SwaggerDoc("v1", new() { Title = "Products API", Version = "v1" });
	var xml = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
	var xmlPath = Path.Combine(AppContext.BaseDirectory, xml);
	if (File.Exists(xmlPath)) options.IncludeXmlComments(xmlPath);
});

// FluentValidation
builder.Services.AddValidatorsFromAssemblyContaining<ProductsSearchQueryValidator>();
builder.Services.AddProblemDetails();
builder.Services.AddFluentValidationRulesToSwagger();

// CORS - allow Angular dev server
builder.Services.AddCors(options =>
{
	options.AddPolicy("AllowAngularDev", policy =>
	{
		policy.WithOrigins("http://localhost:4200")
			  .AllowAnyHeader()
			  .AllowAnyMethod()
			  .AllowCredentials()
			  .WithExposedHeaders("ETag", "X-Total-Count", "X-Page", "X-Page-Size");
	});
});


// Repo & services
builder.Services.AddAdsRepository(builder.Configuration);
builder.Services.AddSingleton<ProductService>();
builder.Services.AddSingleton<IPhotoService, PhotoService>();

// Error handling
builder.Services.AddProblemDetails();

var app = builder.Build();

// Error middleware
app.UseGlobalErrorHandler();

// Idempotency header capture (before request logging so it's available downstream)
app.UseIdempotencyKey();

// Request logging + correlation
app.UseStructuredRequestLogging();

// Enable CORS
app.UseCors("AllowAngularDev");

// Static files for uploads
app.UseStaticFiles();

// Swagger UI
app.UseSwagger();
app.UseSwaggerUI(c =>
{
	c.SwaggerEndpoint("/swagger/v1/swagger.json", "Products API v1");
	c.RoutePrefix = string.Empty;
});

//Validation filter on /api
//var api = app.MapGroup("/api");
//api.AddEndpointFilter(new ValidationFilter());

// Map endpoints
app.MapProductsEndpoints();

// Health
app.MapHealthChecks();

// Initialize repository - skip during tests to avoid KeyVault resolution issues
if (!app.Environment.IsEnvironment("Test"))
{
    await app.InitializeAdsRepositoryAsync();
}

app.Run();

// Expose Program class for WebApplicationFactory in integration tests
public partial class Program { }
