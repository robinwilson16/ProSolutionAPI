using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Identity;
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

// Add ASP.NET Core Identity services (users + roles)
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    // Configure password/lockout settings as needed
    options.Password.RequireDigit = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;
})
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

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
        options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                // Check that the token's jti hasn't been revoked
                var jti = ctx.Principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti)?.Value;
                var userId = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(jti) || string.IsNullOrEmpty(userId))
                {
                    ctx.Fail("Invalid token");
                    return;
                }

                var db = ctx.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                var token = await db.AccessTokens.SingleOrDefaultAsync(t => t.Jti == jti && t.UserId == userId);
                if (token == null || token.Revoked)
                {
                    ctx.Fail("Token revoked or not recognized");
                }
            }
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

// Ensure databases are created and seed Identity roles and demo user if none exists
using (var scope = app.Services.CreateScope())
{
    // Ensure databases are created
    var appDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var misDb = scope.ServiceProvider.GetRequiredService<MISDbContext>();
    // Apply any pending EF Core migrations before seeding
    appDb.Database.MigrateAsync().GetAwaiter().GetResult();
    //misDb.Database.MigrateAsync().GetAwaiter().GetResult();

    // Seed Identity roles and demo Identity user using UserManager/RoleManager
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    var defaultRole = "User";
    if (!roleManager.RoleExistsAsync(defaultRole).GetAwaiter().GetResult())
    {
        roleManager.CreateAsync(new IdentityRole(defaultRole)).GetAwaiter().GetResult();
    }

    // Ensure an Admin role exists
    var adminRole = "Admin";
    if (!roleManager.RoleExistsAsync(adminRole).GetAwaiter().GetResult())
    {
        roleManager.CreateAsync(new IdentityRole(adminRole)).GetAwaiter().GetResult();
    }

    var demoUserName = "test";
    var demoPassword = "password";
    var identityUser = userManager.FindByNameAsync(demoUserName).GetAwaiter().GetResult();
    if (identityUser == null)
    {
        identityUser = new IdentityUser { UserName = demoUserName };
        var created = userManager.CreateAsync(identityUser, demoPassword).GetAwaiter().GetResult();
        if (created.Succeeded)
        {
            userManager.AddToRoleAsync(identityUser, defaultRole).GetAwaiter().GetResult();
        }
    }

    // Ensure an admin user exists and is assigned the Admin role
    var adminUserName = builder.Configuration["Admin:User"] ?? "admin";
    var adminPassword = builder.Configuration["Admin:Password"] ?? "Admin@123";
    var adminUser = userManager.FindByNameAsync(adminUserName).GetAwaiter().GetResult();
    if (adminUser == null)
    {
        adminUser = new IdentityUser { UserName = adminUserName };
        var adminCreated = userManager.CreateAsync(adminUser, adminPassword).GetAwaiter().GetResult();
        if (adminCreated.Succeeded)
        {
            userManager.AddToRoleAsync(adminUser, adminRole).GetAwaiter().GetResult();
            // also ensure admin has the default User role
            if (!userManager.IsInRoleAsync(adminUser, defaultRole).GetAwaiter().GetResult())
            {
                userManager.AddToRoleAsync(adminUser, defaultRole).GetAwaiter().GetResult();
            }
        }
    }
    // Seeding completed (no-op change to ensure async seeding block ends correctly)
}

app.Run();
