using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using TerminkoBackend.Infrastructure.Auth;
using TerminkoBackend.Infrastructure.Jobs;
using TerminkoBackend.Infrastructure.Persistence;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddOpenApi();

string connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

// DEMO auth: the user is identified by the X-User-Email header (see EmailHeaderAuthenticationHandler).
builder.Services.AddAuthentication(EmailHeaderAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, EmailHeaderAuthenticationHandler>(EmailHeaderAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddOptions<SessionGeneratorOptions>()
    .Bind(builder.Configuration.GetSection(SessionGeneratorOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddScoped<SessionGenerator>();
builder.Services.AddHostedService<SessionGeneratorJob>();

WebApplication app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();