using System.Text.Json.Serialization;
using MyApp.Api.Extensions;
using MyApp.Api.OpenApi;
using MyApp.Api.Middleware;
using MyApp.Api.Services;
using MyApp.BLL;
using MyApp.BLL.Seed;
using MyApp.BLL.Services;
using MyApp.DAL.Seed;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddBll(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IFileStorage, LocalFileStorage>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .WithExposedHeaders("Location")));

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<ApiInfoTransformer>();
    options.AddOperationTransformer<AuthorizeOperationTransformer>();
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "MyApp API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "MyApp API";
        options.EnablePersistAuthorization();
    });
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await DbSeeder.SeedAsync(app.Services, app.Configuration["SeedAdmin:Email"], app.Configuration["SeedAdmin:Password"]);

if (app.Configuration.GetValue<bool>("DemoData:Enabled"))
    await DemoCatalogSeeder.SeedAsync(app.Services, Path.Combine(app.Environment.ContentRootPath, "SeedData"));

app.Run();
