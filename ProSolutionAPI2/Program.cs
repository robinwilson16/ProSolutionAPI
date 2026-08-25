using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ProSolutionAPI.Helpers;
using ProSolutionAPI.Services;
using ProSolutionAPI2;
using ProSolutionAPI2.Data;
using ProSolutionAPI2.Interfaces;
using ProSolutionAPI2.Models;
using ProSolutionAPI2.Utilities;
using Scalar.AspNetCore;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

// Database Connections
string? connectionStringMIS = DatabaseHelper.GetConnectionString("DatabaseConnectionMIS", builder.Configuration);
string? connectionStringApp = DatabaseHelper.GetConnectionString("DatabaseConnectionApp", builder.Configuration);

// Use SQL Server for Identity DB. Connection string in appsettings.json under ConnectionStrings:DefaultConnection
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionStringApp));
builder.Services.AddDbContext<MISDbContext>(options =>
    options.UseSqlServer(connectionStringMIS));

// Configure JWT bearer authentication
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];

if (!string.IsNullOrEmpty(jwtKey))
{
    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = true;
        options.SaveToken = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });
}

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
//builder.Services.AddOpenApi();
builder.Services.AddOpenApi(options =>
{
    // Register the transformer class
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();

    // Registers the individual endpoint permission rules
    options.AddOperationTransformer<AuthOperationTransformer>();
});

//Add Services Here
builder.Services.AddScoped<ICourseMarketingData, CourseMarketingDataService>();

//Allow access from another URL
var origins = builder.Configuration.GetSection("APIEndpoints").Get<string[]>();

builder.Services.AddCors(options =>
    options.AddPolicy("origins",
        policy =>
        {
            policy.WithOrigins(origins ?? Array.Empty<string>())
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
        })
);

var app = builder.Build();

// Configure the HTTP request pipeline.
//if (app.Environment.IsDevelopment())
//{
//    app.MapOpenApi();
//}

app.MapOpenApi();

app.MapScalarApiReference(options =>
{
options
    .WithTitle("ProSolution API")
    .WithTheme(ScalarTheme.Default)
    .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);
    //.AddPreferredSecuritySchemes("Bearer")
    // Configure the Scalar authentication helper so the UI only needs the raw token value.
    // The Scalar UI will prompt for a Name/Value pair; users should enter:
    //   Name: Authorization
    //   Value: <raw-token>
    // This configuration tells the Scalar generator to send the header as
    // Authorization: Bearer <value> (it will prepend the scheme automatically).
    //.AddHttpAuthentication("Bearer", auth =>
    //{
    // Intentionally left blank so callers supply the token per-request.
    // The Scalar UI or generated clients should send the Authorization header
    // as: Authorization: Bearer <token>
    //});

    var hasProtectedEndpoints = typeof(Program).Assembly.GetTypes().Where(t => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t)).SelectMany(t => t.GetMethods()).Any(m => m.GetCustomAttributes(true).Any(a => a is Microsoft.AspNetCore.Authorization.AuthorizeAttribute));
    if (hasProtectedEndpoints) { options.AddPreferredSecuritySchemes("Bearer"); options.AddHttpAuthentication("Bearer", auth => { /* ... */ }); }
});

//Error Handling
if (app.Environment.IsDevelopment())
{
    //Better for displaying error messages when API called from browser
    //app.UseDeveloperExceptionPage();

    //Better for displaying error messages when API called from Scalar
    app.UseMiddleware<ProSolutionAPI2.Middleware.ExceptionMiddleware>();
}
else
{
    app.UseMiddleware<ProSolutionAPI2.Middleware.ExceptionMiddleware>();
}

app.UseHttpsRedirection();

app.UseCors("origins"); //Enable cors access using URLs above

// Normalize Authorization header: if a client (e.g. Scalar UI) submits the raw token
// without the "Bearer " prefix, add it so JwtBearer middleware can validate it.
//app.Use(async (context, next) =>
//{
//    // Lightweight masking helper to avoid logging full tokens
//    static string MaskToken(string? token)
//    {
//        if (string.IsNullOrEmpty(token)) return "<empty>";
//        if (token.Length <= 8) return "****";
//        return token.Substring(0, 4) + "..." + token.Substring(token.Length - 4);
//    }

//    var logger = app.Logger;

//    if (context.Request.Headers.TryGetValue("Authorization", out var authVals))
//    {
//        var val = authVals.ToString();
//        if (string.IsNullOrWhiteSpace(val))
//        {
//            logger.LogDebug("Authorization header present but empty");
//        }
//        else if (!val.StartsWith("Bearer ", System.StringComparison.OrdinalIgnoreCase))
//        {
//            logger.LogInformation("Normalizing Authorization header (no scheme supplied). Incoming value: {preview}", MaskToken(val));
//            context.Request.Headers["Authorization"] = "Bearer " + val;
//            logger.LogDebug("Authorization header normalized to Bearer scheme. Preview: {preview}", MaskToken(("Bearer " + val)));
//        }
//        else
//        {
//            logger.LogDebug("Authorization header already contains Bearer scheme. Preview: {preview}", MaskToken(val));
//        }
//    }
//    else
//    {
//        logger.LogTrace("No Authorization header present on request {method} {path}", context.Request.Method, context.Request.Path);
//    }

//    await next();
//});

// Authentication must come before Authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Ensure database is created and seed demo user if none exists
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.EnsureCreated();
    if (!db.Users.Any())
    {
        var demo = new User
        {
            Username = "test",
            PasswordHash = PasswordHasher.Hash("password")
        };
        db.Users.Add(demo);
        db.SaveChanges();
    }
}

app.Run();
