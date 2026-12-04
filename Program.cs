using MedicionPQ.Data;
using MedicionPQ.Logging;
using MedicionPQ.Middleware;
using MedicionPQ.Modelos;
using MedicionPQ.Modelos.Medidores;
using MedicionPQ.Services;
using MedicionPQ.Services.Medidores;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Display;
using System.Text;



// Punto de entrada: configura los servicios y el flujo HTTP de la API.
var builder = WebApplication.CreateBuilder(args);

/*builder.Configuration
    .AddJsonFile("Jsons/appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"Jsons/appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();
*/

// Configura Serilog como el sistema de logs de la API.
// Escribe cada entrada en la consola y en un archivo .txt por día dentro de la carpeta Logs. El archivo cambia solo a
// medianoche aunque la API no se reinicie; se conservan Logs:DiasRetenidos días (90 por defecto, 0 = no borrar).
// Formato: fecha y hora, nivel (INF, WRN, ERR, FTL) y mensaje; si hay una excepción, su detalle en las líneas siguientes.
const string formatoLog = "{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {Message:lj}{NewLine}{Exception}";
builder.Host.UseSerilog((context, configuracion) => configuracion
    .MinimumLevel.Information()
    // Los mensajes internos de ASP.NET Core y EF Core solo se registran si son advertencias o errores.
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("System", LogEventLevel.Warning)
    // Muestra la dirección donde escucha la API ("Now listening on...") al iniciar.
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    // Las excepciones no controladas ya las registra RegistroSolicitudesMiddleware; esto evita duplicarlas.
    .MinimumLevel.Override("Microsoft.AspNetCore.Diagnostics", LogEventLevel.Fatal)
    // EF Core escribe por su cuenta cada consulta o guardado que falla (en inglés y con la pila completa);
    // como la API no tiene procesos en segundo plano que usen la base, todo error de base de datos pasa por una
    // solicitud y RegistroSolicitudesMiddleware lo registra una sola vez, explicado en español.
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Fatal)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Query", LogEventLevel.Fatal)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Update", LogEventLevel.Fatal)
    .WriteTo.Console(outputTemplate: formatoLog)
    // ArchivoLogDiarioSink abre, escribe y cierra el archivo en cada entrada, así el log del día se puede
    // abrir con cualquier programa (Bloc de notas, Excel, VS Code) mientras la API está corriendo.
    .WriteTo.Sink(new ArchivoLogDiarioSink(
        Path.Combine(context.HostingEnvironment.ContentRootPath, "Logs"),
        new MessageTemplateTextFormatter(formatoLog),
        diasRetenidos: Math.Max(0, context.Configuration.GetValue("Logs:DiasRetenidos", 90)))));

// Aísla las llaves de desarrollo en el proyecto para no reutilizar un key ring DPAPI incompatible.
if (builder.Environment.IsDevelopment() && OperatingSystem.IsWindows())
{
    var dataProtectionKeysPath = Path.Combine(builder.Environment.ContentRootPath, ".dataprotection-keys");
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}

// Registra los controladores que publican los endpoints REST.
builder.Services.AddControllers();

// Publica OpenAPI y Swagger UI en desarrollo, con esquemas JWT y comentarios XML.
builder.Services.AddSwaggerGen(options =>
{
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "MedicionPQ.xml"), includeControllerXmlComments: true);
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "MedicionPQ API",
        Version = "v1",
        Description = "API de autenticación y administración de usuarios."
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Pega el JWT devuelto por /api/Auth/login. Swagger agrega el prefijo Bearer."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
    });
});

// Permite saber, fuera de los controladores, qué usuario hizo la solicitud actual (lo usa la auditoría).
builder.Services.AddHttpContextAccessor();
// Registra en el log cada alta, modificación y eliminación de datos con sus valores anteriores y nuevos.
builder.Services.AddScoped<AuditoriaInterceptor>();

// Configura Entity Framework Core para usar SQL Server con la cadena DefaultConnection.
// El interceptor de auditoría se ejecuta en cada SaveChangesAsync() de cualquier servicio.
builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
           .AddInterceptors(serviceProvider.GetRequiredService<AuditoriaInterceptor>()));

// Registra servicios de negocio con ciclo de vida por solicitud HTTP.
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
// Envío de correos por SMTP (sección Email); en desarrollo, sin Email:Host configurado, los muestra solo en la consola.
builder.Services.AddScoped<IEmailService, EmailService>();
// Cambio de contraseña con código de verificación de 6 dígitos enviado por correo (único camino para cambiarla).
builder.Services.AddScoped<IRecuperacionContrasenaService, RecuperacionContrasenaService>();
// Registra las operaciones de consulta, alta y actualización de controladores RF.
builder.Services.AddScoped<IControladorRFService, ControladorRFService>();
// Servicio para validar la relación con ControladorRF y guardar medidores QP.
builder.Services.AddScoped<IMedidorQPService, MedidorQPService>();
// Servicio para consultar, agregar, editar y eliminar eventos configurables.
builder.Services.AddScoped<IEventosConfigService, EventosConfigService>();
// Servicio para consultar y administrar el catálogo de unidades.
builder.Services.AddScoped<IUnidadService, UnidadService>();
// Servicio para consultar y administrar los registros de eventos.
builder.Services.AddScoped<IEventosRegService, EventosRegService>();
// Servicios para consultar y administrar ambos catálogos IO.
builder.Services.AddScoped<IIOGrupoElectricoService, IOGrupoElectricoService>();
builder.Services.AddScoped<IIOGrupoFuncionalService, IOGrupoFuncionalService>();
// Servicio para consultar puntos IO y revalidar la contraseña en cada edición administrativa.
builder.Services.AddScoped<IPuntosIOService, PuntosIOService>();
// Servicio de consulta de vistas de medición y edición de lecturas con revalidación administrativa.
builder.Services.AddScoped<IMedicion5MService, Medicion5MService>();
builder.Services.AddScoped<IPasswordService, PasswordService>();
// Servicio para leer los archivos de log desde el endpoint /api/Logs.
builder.Services.AddScoped<ILogService, LogService>();
builder.Services.AddScoped<TokenService>();
// Registra el servicio de variables eléctricas (Vars5M) para inyección de dependencias.
builder.Services.AddScoped<IVars5MService, Vars5MService>();
// Lectura de ResumenRecoleccion (bitácora del programa de recolección) para /api/ResumenRecoleccion.
builder.Services.AddScoped<IResumenRecoleccionService, ResumenRecoleccionService>();
// Lectura en crudo de los logs del recolector (RecolectorPQ:CarpetaLogs) para /api/LogsRecolector.
builder.Services.Configure<RecolectorPQOptions>(builder.Configuration.GetSection(RecolectorPQOptions.Seccion));
builder.Services.AddScoped<ILogsRecolectorService, LogsRecolectorService>();

// Comprueba la configuración JWT antes de iniciar para evitar emitir tokens con datos incompletos.
var jwtKey = builder.Configuration["Jwt:Key"];
var jwtIssuer = builder.Configuration["Jwt:Issuer"];
var jwtAudience = builder.Configuration["Jwt:Audience"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Configura Jwt:Key con una clave secreta de al menos 32 bytes mediante User Secrets o una variable de entorno.");
if (string.IsNullOrWhiteSpace(jwtIssuer) || string.IsNullOrWhiteSpace(jwtAudience))
    throw new InvalidOperationException("Configura Jwt:Issuer y Jwt:Audience antes de iniciar la API.");

// Valida firma, emisor, audiencia y vigencia de cada token Bearer entrante.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.Zero
        };
    });

// Habilita la aplicación de atributos [Authorize] en controladores y acciones.
builder.Services.AddAuthorization();

// Limita CORS a los orígenes del navegador configurados para el frontend.
builder.Services.AddEndpointsApiExplorer();
var frontendOrigins = builder.Configuration.GetSection("Frontend:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    if (frontendOrigins.Length > 0)
        policy.WithOrigins(frontendOrigins).AllowAnyHeader().AllowAnyMethod();
}));

// Valida la configuración de los archivos JSON de protocolo y transporte antes de iniciar la API.
builder.Services.AddOptions<FuenteDatosOptions>()
    .Bind(builder.Configuration.GetSection(FuenteDatosOptions.Seccion))
    .Validate(o => !string.IsNullOrWhiteSpace(o.Archivos.Protocolo)
                && !string.IsNullOrWhiteSpace(o.Archivos.Transporte),
              "Configura FuenteDatos:Archivos:Protocolo y Transporte.")
    .ValidateOnStart();

// La conexión funciona independientemente del punto; Sincronizar busca por IdPunto en PuntosIO.
builder.Services.AddOptions<PuntoSincronizarOptions>()
    .Bind(builder.Configuration.GetSection(PuntoSincronizarOptions.SectionName))
    .Validate(opciones => opciones.IdPunto > 0,
        "Configura un IdPunto válido en Sincronizacion:Punto:IdPunto.")
    .ValidateOnStart();

builder.Services.AddSingleton<JsonStore>();

// Añade el documento OpenAPI nativo de ASP.NET Core.
builder.Services.AddOpenApi();

builder.Services.AddScoped<IConexionMedidorService, ConexionMedidorService>();
builder.Services.AddSingleton<ComsPQClient>();

var app = builder.Build();


// Crea una sola vez el administrador inicial cuando se configura una contraseña de bootstrap externa.
await using (var scope = app.Services.CreateAsyncScope())
{
    await BootstrapAdminSeeder.SeedAsync(scope.ServiceProvider);
}

// Autentica primero para adjuntar identidad cuando exista; registra después toda petición HTTP,
// incluidas las que luego responda Swagger, HTTPS, CORS o autorización.
app.UseAuthentication();
app.UseMiddleware<RegistroSolicitudesMiddleware>();

// En desarrollo habilita la interfaz de Swagger y el documento OpenAPI.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Redirige HTTP a HTTPS y procesa CORS antes de autenticación y autorización.
app.UseHttpsRedirection();
app.UseCors("Frontend");

// Comprueba los permisos después del registro para que también queden logueadas las respuestas 401/403.
app.UseAuthorization();

// Asocia las rutas declaradas en los controladores y comienza a escuchar solicitudes.
app.MapControllers();
app.Run();
