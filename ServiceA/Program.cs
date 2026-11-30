using System.Text;
using CoreWCF;
using CoreWCF.Configuration;
using CoreWCF.Description;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using ServiceA.Services;
using ServiceA.Soap;
using ServiceA.WebSockets;

var builder = WebApplication.CreateBuilder(args);

// Configure Kestrel to listen on port 5001 for HTTP/1.1 (REST, SOAP, WebSocket)
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5001, listenOptions =>
    {
        listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1;
    });
});

// Register Core Singletons
builder.Services.AddSingleton<BookingStore>();
builder.Services.AddSingleton<BookingWebSocketManager>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<GrpcCapacityClient>();

// Add Controllers
builder.Services.AddControllers();

// Add CoreWCF (SOAP)
builder.Services.AddServiceModelServices();
builder.Services.AddServiceModelMetadata();
builder.Services.AddTransient<AvailabilityService>();

// Configure JWT Authentication
var jwtSecretKey = builder.Configuration["Jwt:SecretKey"] ??
                   Environment.GetEnvironmentVariable("JWT_SECRET_KEY") ??
                   "SCM-4008-Super-Secure-Secret-Key-Must-Be-At-Least-256-Bits-Long-2026!";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "SCM-4008-AuthServer";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "SCM-4008-Microservices";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
});

// Configure Swagger/OpenAPI with JWT Bearer auth
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "SCM-4008 Booking Service API",
        Version = "v1",
        Description = "Microservice A for Events: Booking & Ticket Capacity. Student ID: 2124007 (N=4008). Enforces max 3 seats per booking."
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\". Use /api/auth/token to generate one.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Enable Swagger
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "SCM-4008 Booking Service v1");
    c.RoutePrefix = "swagger";
});

// Enable WebSockets
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(30)
});

// WebSocket Endpoint Handler
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/ws")
    {
        if (context.WebSockets.IsWebSocketRequest)
        {
            var webSocket = await context.WebSockets.AcceptWebSocketAsync();
            var wsManager = context.RequestServices.GetRequiredService<BookingWebSocketManager>();
            var jwtService = context.RequestServices.GetRequiredService<JwtTokenService>();
            var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();

            await WebSocketHandler.HandleAsync(context, webSocket, wsManager, jwtService, logger);
            return;
        }
        else
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Expected a WebSocket upgrade request.");
            return;
        }
    }
    await next();
});

// Configure CoreWCF SOAP Pipeline
app.UseServiceModel(serviceBuilder =>
{
    serviceBuilder.AddService<AvailabilityService>();
    serviceBuilder.AddServiceEndpoint<AvailabilityService, IAvailabilityService>(
        new BasicHttpBinding(), "/AvailabilityService.svc");

    var serviceMetadataBehavior = app.Services.GetRequiredService<ServiceMetadataBehavior>();
    serviceMetadataBehavior.HttpGetEnabled = true;
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapGet("/", () => Results.Ok(new
{
    service = "ServiceA - Booking Service",
    studentName = "Omar Youssef",
    studentId = "2124007",
    assignmentNumber = 4008,
    project = "Events: Booking / Ticket capacity",
    businessRule = "Reserve no more than 3 seats per booking",
    apis = new
    {
        rest = "/api/bookings",
        auth = "/api/auth/token",
        swagger = "/swagger",
        soapWsdl = "/AvailabilityService.svc?wsdl",
        webSocket = "/ws"
    }
}));

app.Run();
