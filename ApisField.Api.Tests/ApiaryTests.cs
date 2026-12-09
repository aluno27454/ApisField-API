using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ApisField.Api.Tests;

/// <summary>Testes das rotas dos apiários: acesso, validação, resumo das colmeias e o 409 ao apagar.</summary>
public class ApiaryTests
{
    private record ApiaryDto(int Id, string Name, string Label, double Latitude, double Longitude, int OwnerId,
        int HiveCount, string? Status);

    private static int ApiaryId(ApiFactory f, string name) => f.Query(db => db.Apiaries.Single(a => a.Name == name).Id);
    private static int UserId(ApiFactory f, string email) => f.Query(db => db.Users.Single(u => u.Email == email).Id);

    /// <summary>Corpo válido de um apiário. Cada teste muda só o campo que lhe interessa.</summary>
    private static Dictionary<string, object?> Corpo(string? campo = null, object? valor = null)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["name"] = "Apiário Novo",
            ["label"] = "Serra de Tomar",
            ["latitude"] = 39.62,
            ["longitude"] = -8.39,
        };
        if (campo is not null) corpo[campo] = valor;
        return corpo;
    }

    private static async Task<ApiaryDto> CriarAsync(HttpClient client, Dictionary<string, object?> corpo)
    {
        var res = await client.PostAsJsonAsync("/api/apiaries", corpo);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiaryDto>())!;
    }

    // ---- Listar e ler ----

    [Fact]
    public async Task Lista_SoTrazOsMeusApiarios_EOAdminVeTodos()
    {
        using var f = new ApiFactory();

        var doAndre = (await (await f.AndreAsync()).GetFromJsonAsync<ApiaryDto[]>("/api/apiaries"))!;
        var doSamuel = (await (await f.SamuelAsync()).GetFromJsonAsync<ApiaryDto[]>("/api/apiaries"))!;
        var doAdmin = (await (await f.AdminAsync()).GetFromJsonAsync<ApiaryDto[]>("/api/apiaries"))!;

        Assert.Equal(2, doAndre.Length);
        Assert.All(doAndre, a => Assert.Equal(UserId(f, "andre@apisfield.pt"), a.OwnerId));
        Assert.Single(doSamuel);
        Assert.Equal(3, doAdmin.Length);
    }

    [Fact]
    public async Task Lista_TemONumeroDeColmeias_EOPiorEstadoEntreElas()
    {
        using var f = new ApiFactory();
        var apiarios = (await (await f.AdminAsync()).GetFromJsonAsync<ApiaryDto[]>("/api/apiaries"))!
            .ToDictionary(a => a.Name);

        // Nabão: "Colmeia do Nabão" (healthy) e "Alecrim" (warning, CO₂).
        Assert.Equal((2, "warning"), (apiarios["Apiário do Nabão"].HiveCount, apiarios["Apiário do Nabão"].Status));
        // Paialvo: "Sobreiro Velho" (danger, vespa) e "Olival de Paialvo" (warning, bateria).
        Assert.Equal((2, "danger"), (apiarios["Apiário de Paialvo"].HiveCount, apiarios["Apiário de Paialvo"].Status));
        Assert.Equal((2, "healthy"), (apiarios["Apiário de Olalhas"].HiveCount, apiarios["Apiário de Olalhas"].Status));
    }

    [Fact]
    public async Task Detalhe_SaiNoFormatoDoContrato()
    {
        using var f = new ApiFactory();
        var json = await (await f.AndreAsync())
            .GetFromJsonAsync<JsonElement>($"/api/apiaries/{ApiaryId(f, "Apiário do Nabão")}");

        Assert.Equal(["id", "name", "label", "latitude", "longitude", "ownerId", "hiveCount", "status"],
            json.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Margem do Nabão, Tomar", json.GetProperty("label").GetString());
    }

    [Fact]
    public async Task ApiarioDeOutroUtilizador_Devolve404EmTodasAsRotas_ENaoMudaNada()
    {
        using var f = new ApiFactory();
        var samuel = await f.SamuelAsync();
        var id = ApiaryId(f, "Apiário do Nabão"); // do André

        Assert.Equal(HttpStatusCode.NotFound, (await samuel.GetAsync($"/api/apiaries/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await samuel.PutAsJsonAsync($"/api/apiaries/{id}", Corpo())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await samuel.DeleteAsync($"/api/apiaries/{id}")).StatusCode);

        Assert.Equal("Apiário do Nabão", f.Query(db => db.Apiaries.Single(a => a.Id == id).Name));
    }

    [Fact]
    public async Task SemToken_Devolve401()
    {
        using var f = new ApiFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/api/apiaries")).StatusCode);
    }

    // ---- Criar, editar e apagar ----

    [Fact]
    public async Task Criar_Devolve201_ComOApiarioDoUtilizador_SemColmeias()
    {
        using var f = new ApiFactory();
        var samuel = await f.SamuelAsync();

        var res = await samuel.PostAsJsonAsync("/api/apiaries", Corpo("name", "  Apiário Novo  "));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var apiario = (await res.Content.ReadFromJsonAsync<ApiaryDto>())!;
        Assert.Equal($"/api/apiaries/{apiario.Id}", res.Headers.Location!.OriginalString);
        Assert.Equal(new ApiaryDto(apiario.Id, "Apiário Novo", "Serra de Tomar", 39.62, -8.39,
            UserId(f, "samuel@apisfield.pt"), 0, null), apiario); // sem colmeias não há estado
        Assert.Equal(2, (await samuel.GetFromJsonAsync<ApiaryDto[]>("/api/apiaries"))!.Length);
    }

    [Fact]
    public async Task Criar_SemLabel_FicaVazia()
    {
        using var f = new ApiFactory();
        var apiario = await CriarAsync(await f.AndreAsync(), Corpo().Where(kv => kv.Key != "label").ToDictionary());

        Assert.Equal("", apiario.Label);
    }

    [Fact]
    public async Task Editar_MudaOsDados_MasNaoODono_EAsColmeiasAcompanham()
    {
        using var f = new ApiFactory();
        var id = ApiaryId(f, "Apiário do Nabão"); // do André
        var colmeia = f.Query(db => db.Hives.Single(h => h.Name == "Alecrim").Id);

        // O admin pode editar os apiários de todos.
        var res = await (await f.AdminAsync()).PutAsJsonAsync($"/api/apiaries/{id}", Corpo());

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var apiario = (await res.Content.ReadFromJsonAsync<ApiaryDto>())!;
        Assert.Equal(("Apiário Novo", 39.62, -8.39), (apiario.Name, apiario.Latitude, apiario.Longitude));
        Assert.Equal(UserId(f, "andre@apisfield.pt"), apiario.OwnerId);
        Assert.Equal(2, apiario.HiveCount);

        // As colmeias não têm coordenadas próprias: passam a mostrar as novas do apiário.
        var location = (await (await f.AndreAsync()).GetFromJsonAsync<JsonElement>($"/api/hives/{colmeia}"))
            .GetProperty("location");
        Assert.Equal(39.62, location.GetProperty("latitude").GetDouble());
        Assert.Equal("Serra de Tomar", location.GetProperty("label").GetString());
    }

    [Fact]
    public async Task Apagar_SemColmeias_Devolve204()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();
        var apiario = await CriarAsync(andre, Corpo());

        Assert.Equal(HttpStatusCode.NoContent, (await andre.DeleteAsync($"/api/apiaries/{apiario.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await andre.GetAsync($"/api/apiaries/{apiario.Id}")).StatusCode);
    }

    [Fact]
    public async Task Apagar_ComColmeias_Devolve409_ENaoApagaNada()
    {
        using var f = new ApiFactory();
        var id = ApiaryId(f, "Apiário de Olalhas");

        var res = await (await f.SamuelAsync()).DeleteAsync($"/api/apiaries/{id}");

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        var problem = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(409, problem.GetProperty("status").GetInt32());
        // A app trata o utilizador por "tu".
        Assert.Equal("O apiário tem colmeias. Apaga-as ou muda-as para outro apiário primeiro.",
            problem.GetProperty("title").GetString());
        Assert.Equal(2, f.Query(db => db.Hives.Count(h => h.ApiaryId == id)));
    }

    [Fact]
    public async Task Apagar_DepoisDeApagarAsColmeias_Devolve204()
    {
        using var f = new ApiFactory();
        var samuel = await f.SamuelAsync();
        var id = ApiaryId(f, "Apiário de Olalhas");

        foreach (var colmeia in f.Query(db => db.Hives.Where(h => h.ApiaryId == id).Select(h => h.Id).ToList()))
            Assert.Equal(HttpStatusCode.NoContent, (await samuel.DeleteAsync($"/api/hives/{colmeia}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await samuel.DeleteAsync($"/api/apiaries/{id}")).StatusCode);
    }

    // ---- Validação ----

    public static TheoryData<string, object?> Invalidos => new()
    {
        { "name", null },
        { "name", "M" },
        { "name", "   " },
        { "name", new string('a', 61) },
        { "label", new string('a', 101) },
        { "latitude", null },
        { "latitude", 90.1 },
        { "latitude", -90.1 },
        { "longitude", null },
        { "longitude", 180.1 },
        { "longitude", -180.1 },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task CampoInvalido_Devolve400ComOErroNesseCampo_AoCriarEAoEditar(string campo, object? valor)
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();

        HttpResponseMessage[] respostas =
        [
            await andre.PostAsJsonAsync("/api/apiaries", Corpo(campo, valor)),
            await andre.PutAsJsonAsync($"/api/apiaries/{ApiaryId(f, "Apiário do Nabão")}", Corpo(campo, valor)),
        ];

        foreach (var res in respostas)
        {
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var errors = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
            Assert.Equal([campo], errors.EnumerateObject().Select(e => e.Name));
        }
        Assert.Equal(3, f.Query(db => db.Apiaries.Count()));
    }

    [Fact]
    public async Task ValoresNoLimite_SaoAceites()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();

        await CriarAsync(andre, Corpo("name", new string('a', 60)));
        await CriarAsync(andre, Corpo("name", "Ab"));
        await CriarAsync(andre, Corpo("label", new string('a', 100)));
        var canto = Corpo("latitude", 90.0);
        canto["longitude"] = -180.0;
        await CriarAsync(andre, canto);
    }
}
