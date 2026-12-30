using System.Reflection;
using EfCoreNPlusOneDemo.Data;
using EfCoreNPlusOneDemo.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "EF Core N+1 Query Demo API",
        Version = "v1",
        Description = "Side-by-side demonstration of the EF Core N+1 query bottleneck (/api/orders/slow) vs. eager loading & projection optimization (/api/orders/fast)."
    });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

// Scoped per HTTP request so each request gets an isolated SQL command counter.
builder.Services.AddScoped<QueryCountInterceptor>();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=orders_demo.db";

builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
{
    options.UseSqlite(connectionString)
           .AddInterceptors(serviceProvider.GetRequiredService<QueryCountInterceptor>());

    if (builder.Environment.IsDevelopment())
    {
        options.EnableSensitiveDataLogging();
    }
});

var app = builder.Build();

// Automatically create the SQLite database and seed sample data on startup.
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbInitializer.SeedAsync(dbContext);
}

// Keep Swagger UI enabled by default for immediate side-by-side testing.
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "EF Core N+1 Query Demo v1");
    options.RoutePrefix = "swagger";
});

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapControllers();

app.Run();
