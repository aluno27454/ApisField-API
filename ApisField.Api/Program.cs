// Ponto de entrada da ApisField API: regista os serviços, prepara a base de dados e arranca o servidor HTTP.

using System.Text.Json;
using ApisField.Api.Auth;
using ApisField.Api.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// O contrato usa camelCase. As propriedades já saem assim por omissão, mas os campos em "errors" (400)
// são chaves de um dicionário e precisam desta opção: sem ela sairiam "Email" em vez de "email".
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase);

// ---- Autenticação JWT ----
// A chave vem de "Jwt:Key": em desenvolvimento de appsettings.Development.json, em produção da
// variável de ambiente Jwt__Key. Sem chave, a API recusa-se a arrancar.
var signingKey = TokenService.KeyFrom(builder.Configuration["Jwt:Key"]);
builder.Services.AddSingleton(new TokenService(signingKey));
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        // Mantém os nomes dos claims tal como estão no token ("sub", "role"), sem os converter
        // para os nomes longos do .NET.
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = TokenService.Issuer,
            ValidAudience = TokenService.Audience,
            IssuerSigningKey = signingKey,
            RoleClaimType = "role",
            // Sem tolerância extra: um token expirado é recusado logo.
            ClockSkew = TimeSpan.Zero,
        };
    });

// Todas as rotas exigem token, exceto as marcadas com [AllowAnonymous] (health, registo e login).
// Assim uma rota nova fica protegida por omissão, mesmo que alguém se esqueça do [Authorize].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// A connection string vem de appsettings.json ("ConnectionStrings:Default").
// Os testes substituem-na por um ficheiro temporário (ver ApiFactory nos testes).
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Default")));

// Pasta das fotografias: "Photos:Path" (por omissão, a pasta fotos da API).
builder.Services.AddSingleton<PhotoStore>();

var app = builder.Build();

// Cria o esquema e os dados iniciais antes de aceitar pedidos.
// Os passos são idempotentes: num reinício, com a base de dados já preenchida, não fazem nada.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DatabaseFile.Prepare(db);
    Seed.Run(db, app.Configuration["Seed:AdminPassword"]);
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Fica a servir pedidos até o processo ser terminado (Ctrl+C).
app.Run();
