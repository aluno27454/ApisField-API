using ApisField.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ApisField.Api.Tests;

/// <summary>Testes dos dados iniciais criados no arranque da API.</summary>
public class SeedTests
{
    /// <summary>Conta os registos de cada tabela. Aceder a <c>factory.Services</c> arranca a API e, com ela, o seed.</summary>
    private static (int users, int apiaries, int hives, int visits) Counts(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (db.Users.Count(), db.Apiaries.Count(), db.Hives.Count(), db.Visits.Count());
    }

    [Fact]
    public void Seed_CriaDadosIniciais()
    {
        using var factory = new ApiFactory();

        var (users, apiaries, hives, visits) = Counts(factory);

        Assert.Equal(3, users);
        Assert.Equal(3, apiaries);
        Assert.Equal(6, hives);
        Assert.True(visits > 0);
    }

    [Fact]
    public void Seed_ColmeiasDoAndreEmDoisApiarios_EDoSamuelEmUm()
    {
        using var factory = new ApiFactory();

        var porDono = factory.Query(db => db.Hives
            .GroupBy(h => h.Apiary!.Owner!.Email)
            .ToDictionary(g => g.Key, g => (colmeias: g.Count(), apiarios: g.Select(h => h.ApiaryId).Distinct().Count())));

        Assert.Equal((4, 2), porDono["andre@apisfield.pt"]);
        Assert.Equal((2, 1), porDono["samuel@apisfield.pt"]);
    }

    [Fact]
    public void Arranque_CriaAPastaDaBaseDeDados()
    {
        // No Azure, a pasta /home/data ainda não existe no primeiro arranque.
        var folder = Path.Combine(Path.GetTempPath(), $"apisfield-pasta-{Guid.NewGuid():N}");
        try
        {
            using var factory = new ApiFactory(Path.Combine(folder, "data", "apisfield.db"));
            Assert.Equal(3, factory.Query(db => db.Users.Count()));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Arranque_NaoUsaOModoWal()
    {
        // O modo WAL não funciona em discos de rede, como a pasta /home do Azure.
        using var factory = new ApiFactory();
        Assert.Equal("delete", factory.Query(db =>
            db.Database.SqlQueryRaw<string>("SELECT journal_mode AS Value FROM pragma_journal_mode").Single()));
    }

    [Fact]
    public void Seed_NaoDuplicaAoReiniciar()
    {
        // Arranca e para a API mantendo o ficheiro; depois volta a arrancá-la sobre o mesmo ficheiro.
        string path;
        (int, int, int, int) first;
        using (var factory = new ApiFactory { DeleteDbOnDispose = false })
        {
            path = factory.DbPath;
            first = Counts(factory);
        }

        using var restarted = new ApiFactory(path);
        Assert.Equal(first, Counts(restarted));
    }

    [Fact]
    public void Seed_PalavrasPasseGuardadasComHash()
    {
        using var factory = new ApiFactory();
        using var scope = factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Single(u => u.Email == "admin@apisfield.pt");

        Assert.Equal("admin", admin.Role);
        Assert.NotEqual("Admin2026!", admin.PasswordHash);
        Assert.True(PasswordHasher.Verify("Admin2026!", admin.PasswordHash));
        Assert.False(PasswordHasher.Verify("errada", admin.PasswordHash));
    }

    [Theory]
    [InlineData("Seed:AdminPassword", "Admin2026!", "admin", 1)]
    [InlineData("Seed:UserPassword", "Abelha2026!", "user", 2)]
    public void Seed_PalavrasPasseVemDaConfiguracao(string chave, string doReadme, string papel, int contas)
    {
        using var original = new ApiFactory();
        using var factory = original.WithWebHostBuilder(b => b.UseSetting(chave, "OutraPalavra2026!"));
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Where(u => u.Role == papel).ToList();

        Assert.Equal(contas, users.Count);
        Assert.All(users, u =>
        {
            Assert.True(PasswordHasher.Verify("OutraPalavra2026!", u.PasswordHash));
            Assert.False(PasswordHasher.Verify(doReadme, u.PasswordHash));
        });
    }

    [Theory]
    [InlineData("Seed:AdminPassword")]
    [InlineData("Seed:UserPassword")]
    public void Seed_SemPalavraPasse_NaoArranca(string chave)
    {
        using var original = new ApiFactory();
        using var factory = original.WithWebHostBuilder(b => b.UseSetting(chave, ""));

        var erro = Assert.Throws<InvalidOperationException>(() => factory.Services);
        Assert.Contains(chave, erro.Message);
    }

    [Fact]
    public void Datas_LidasDaBaseDeDados_SaoUtc()
    {
        using var factory = new ApiFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Lidas de novo do SQLite (não da cache do contexto), que é onde o fuso se perderia.
        Assert.All(db.Hives.AsNoTracking().Select(h => h.CreatedAt), d => Assert.Equal(DateTimeKind.Utc, d.Kind));
        Assert.All(db.Visits.AsNoTracking().Select(v => v.Date), d => Assert.Equal(DateTimeKind.Utc, d.Kind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("100000.!!!.!!!")]
    [InlineData("0.c2FsdA==.aGFzaA==")]
    public void Verify_HashMalFormado_DevolveFalse(string stored) =>
        Assert.False(PasswordHasher.Verify("Admin2026!", stored));

    [Fact]
    public void HashFicticio_CustaOMesmoQueUmHashNovo_ENaoTemPalavraPasseConhecida()
    {
        // O login usa-o quando o email não existe: com menos iterações, a resposta seria mais rápida
        // e revelava que o email não está registado.
        static string Iteracoes(string hash) => hash.Split('.')[0];

        Assert.Equal(Iteracoes(PasswordHasher.Hash("Mel12345")), Iteracoes(PasswordHasher.Dummy));
        Assert.False(PasswordHasher.Verify("", PasswordHasher.Dummy));
    }
}
