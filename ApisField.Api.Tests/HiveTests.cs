using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ApisField.Api.Tests;

/// <summary>Testes das rotas das colmeias: acesso, apiário, validação, operações e histórico.</summary>
public class HiveTests
{
    private record LocationDto(double Latitude, double Longitude, string Label);
    private record SensorsDto(double TempInterior, double TempExterior, double Humidity, double Weight, double? Co2,
        int Battery, int Signal, bool WaspDetected);
    private record HiveDto(int Id, string Name, string Model, string Status, int ApiaryId, string ApiaryName,
        LocationDto Location, SensorsDto Sensors, DateTime LastUpdate, int OwnerId);
    private record ReadingDto(string Label, DateOnly Date, double Value);
    private record HistoryDto(ReadingDto[] Temperature, ReadingDto[] Weight, ReadingDto[] Co2);

    private static readonly string[] DiasDaSemana = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];

    private static int HiveId(ApiFactory f, string name) => f.Query(db => db.Hives.Single(h => h.Name == name).Id);
    private static int ApiaryId(ApiFactory f, string name) => f.Query(db => db.Apiaries.Single(a => a.Name == name).Id);
    private static int UserId(ApiFactory f, string email) => f.Query(db => db.Users.Single(u => u.Email == email).Id);

    /// <summary>Corpo válido de uma colmeia no apiário indicado. Cada teste muda só o campo que lhe interessa.</summary>
    private static Dictionary<string, object?> Corpo(int apiaryId, string? campo = null, object? valor = null)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["name"] = "Colmeia Nova",
            ["model"] = "pro",
            ["apiaryId"] = apiaryId,
        };
        if (campo is not null) corpo[campo] = valor;
        return corpo;
    }

    private static async Task<HiveDto> CriarAsync(HttpClient client, Dictionary<string, object?> corpo)
    {
        var res = await client.PostAsJsonAsync("/api/hives", corpo);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<HiveDto>())!;
    }

    private static async Task AssertErroNoApiario(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var errors = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(["apiaryId"], errors.EnumerateObject().Select(e => e.Name));
        // A app trata o utilizador por "tu".
        Assert.Equal("O apiário não existe ou não é teu.", errors.GetProperty("apiaryId")[0].GetString());
    }

    // ---- Listar e ler ----

    [Fact]
    public async Task Lista_SoTrazAsMinhasColmeias_EOAdminVeTodas()
    {
        using var f = new ApiFactory();

        var doAndre = (await (await f.AndreAsync()).GetFromJsonAsync<HiveDto[]>("/api/hives"))!;
        var doSamuel = (await (await f.SamuelAsync()).GetFromJsonAsync<HiveDto[]>("/api/hives"))!;
        var doAdmin = (await (await f.AdminAsync()).GetFromJsonAsync<HiveDto[]>("/api/hives"))!;

        Assert.Equal(4, doAndre.Length);
        Assert.All(doAndre, h => Assert.Equal(UserId(f, "andre@apisfield.pt"), h.OwnerId));
        Assert.Equal(2, doSamuel.Length);
        Assert.Equal(6, doAdmin.Length);
    }

    [Fact]
    public async Task Lista_ComApiaryId_SoTrazAsColmeiasDesseApiario()
    {
        using var f = new ApiFactory();
        var apiario = ApiaryId(f, "Apiário do Nabão");

        var hives = (await (await f.AndreAsync()).GetFromJsonAsync<HiveDto[]>($"/api/hives?apiaryId={apiario}"))!;

        Assert.Equal(["Colmeia do Nabão", "Alecrim"], hives.Select(h => h.Name));
        Assert.All(hives, h => Assert.Equal((apiario, "Apiário do Nabão"), (h.ApiaryId, h.ApiaryName)));
    }

    [Fact]
    public async Task Lista_ComApiarioDeOutroUtilizador_Devolve404()
    {
        using var f = new ApiFactory();
        var res = await (await f.SamuelAsync()).GetAsync($"/api/hives?apiaryId={ApiaryId(f, "Apiário do Nabão")}");

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Lista_TemOEstadoOsSensoresEALocalizacaoDoApiario()
    {
        using var f = new ApiFactory();
        var hives = (await (await f.AndreAsync()).GetFromJsonAsync<HiveDto[]>("/api/hives"))!.ToDictionary(h => h.Name);

        Assert.Equal("healthy", hives["Colmeia do Nabão"].Status);
        Assert.Equal("danger", hives["Sobreiro Velho"].Status); // vespa
        Assert.Equal("warning", hives["Alecrim"].Status); // CO₂
        Assert.Equal("warning", hives["Olival de Paialvo"].Status); // bateria

        Assert.True(hives["Sobreiro Velho"].Sensors.WaspDetected);
        Assert.Null(hives["Sobreiro Velho"].Sensors.Co2); // starter
        Assert.NotNull(hives["Colmeia do Nabão"].Sensors.Co2); // pro
        Assert.InRange(hives["Alecrim"].LastUpdate, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow);

        // As duas colmeias do mesmo apiário têm a mesma localização: a do apiário.
        Assert.Equal("Apiário de Paialvo", hives["Sobreiro Velho"].ApiaryName);
        Assert.Equal(new LocationDto(39.5718, -8.4689, "Paialvo"), hives["Sobreiro Velho"].Location);
        Assert.Equal(hives["Sobreiro Velho"].Location, hives["Olival de Paialvo"].Location);
    }

    [Fact]
    public async Task Detalhe_SaiNoFormatoDoContrato()
    {
        using var f = new ApiFactory();
        var json = await (await f.AndreAsync()).GetFromJsonAsync<JsonElement>($"/api/hives/{HiveId(f, "Alecrim")}");

        Assert.Equal(["id", "name", "model", "status", "apiaryId", "apiaryName", "location", "sensors", "lastUpdate", "ownerId"],
            json.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["latitude", "longitude", "label"], json.GetProperty("location").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["tempInterior", "tempExterior", "humidity", "weight", "co2", "battery", "signal", "waspDetected"],
            json.GetProperty("sensors").EnumerateObject().Select(p => p.Name));
        Assert.EndsWith("Z", json.GetProperty("lastUpdate").GetString());
    }

    [Fact]
    public async Task ColmeiaDeOutroUtilizador_Devolve404EmTodasAsRotas_ENaoMudaNada()
    {
        using var f = new ApiFactory();
        var samuel = await f.SamuelAsync();
        var id = HiveId(f, "Alecrim"); // do André
        var corpo = Corpo(ApiaryId(f, "Apiário de Olalhas")); // um apiário do próprio Samuel

        Assert.Equal(HttpStatusCode.NotFound, (await samuel.GetAsync($"/api/hives/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await samuel.GetAsync($"/api/hives/{id}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await samuel.PutAsJsonAsync($"/api/hives/{id}", corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await samuel.DeleteAsync($"/api/hives/{id}")).StatusCode);

        Assert.Equal("Alecrim", f.Query(db => db.Hives.Single(h => h.Id == id).Name));
    }

    [Fact]
    public async Task ColmeiaQueNaoExiste_Devolve404()
    {
        using var f = new ApiFactory();
        Assert.Equal(HttpStatusCode.NotFound, (await (await f.AdminAsync()).GetAsync("/api/hives/9999")).StatusCode);
    }

    [Fact]
    public async Task SemToken_Devolve401()
    {
        using var f = new ApiFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/api/hives")).StatusCode);
    }

    // ---- Criar, editar e apagar ----

    [Fact]
    public async Task Criar_Devolve201_NoApiarioIndicado()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();
        var apiario = ApiaryId(f, "Apiário do Nabão");

        var res = await andre.PostAsJsonAsync("/api/hives", Corpo(apiario, "name", "  Colmeia Nova  "));

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var hive = (await res.Content.ReadFromJsonAsync<HiveDto>())!;
        Assert.Equal($"/api/hives/{hive.Id}", res.Headers.Location!.OriginalString);
        Assert.Equal("Colmeia Nova", hive.Name);
        Assert.Equal((apiario, "Apiário do Nabão"), (hive.ApiaryId, hive.ApiaryName));
        Assert.Equal(new LocationDto(39.6061, -8.4127, "Margem do Nabão, Tomar"), hive.Location);
        Assert.Equal(UserId(f, "andre@apisfield.pt"), hive.OwnerId);
        Assert.Equal("healthy", hive.Status);
        Assert.NotNull(hive.Sensors.Co2);
        Assert.Equal(5, (await andre.GetFromJsonAsync<HiveDto[]>("/api/hives"))!.Length);
    }

    [Fact]
    public async Task Criar_Starter_NaoTemCo2()
    {
        using var f = new ApiFactory();
        var hive = await CriarAsync(await f.SamuelAsync(), Corpo(ApiaryId(f, "Apiário de Olalhas"), "model", "starter"));

        Assert.Null(hive.Sensors.Co2);
    }

    [Fact]
    public async Task Criar_NumApiarioDeOutroUtilizadorOuQueNaoExiste_Devolve400NoApiaryId()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();

        // A mesma resposta nos dois casos, para não revelar que o apiário do Samuel existe.
        await AssertErroNoApiario(await andre.PostAsJsonAsync("/api/hives", Corpo(ApiaryId(f, "Apiário de Olalhas"))));
        await AssertErroNoApiario(await andre.PostAsJsonAsync("/api/hives", Corpo(9999)));
        Assert.Equal(6, f.Query(db => db.Hives.Count()));
    }

    [Fact]
    public async Task Criar_PeloAdminNoApiarioDeOutro_AColmeiaFicaDoDonoDoApiario()
    {
        using var f = new ApiFactory();
        var hive = await CriarAsync(await f.AdminAsync(), Corpo(ApiaryId(f, "Apiário do Nabão")));

        Assert.Equal(UserId(f, "andre@apisfield.pt"), hive.OwnerId);
        Assert.Equal(5, (await (await f.AndreAsync()).GetFromJsonAsync<HiveDto[]>("/api/hives"))!.Length);
    }

    [Fact]
    public async Task Editar_MudaOsDados_MasNaoODono()
    {
        using var f = new ApiFactory();
        var id = HiveId(f, "Colmeia do Nabão"); // pro, do André

        // O admin pode editar as colmeias de todos.
        var res = await (await f.AdminAsync())
            .PutAsJsonAsync($"/api/hives/{id}", Corpo(ApiaryId(f, "Apiário do Nabão"), "model", "starter"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var hive = (await res.Content.ReadFromJsonAsync<HiveDto>())!;
        Assert.Equal("Colmeia Nova", hive.Name);
        Assert.Equal("starter", hive.Model);
        Assert.Null(hive.Sensors.Co2); // passou a starter
        Assert.Equal(UserId(f, "andre@apisfield.pt"), hive.OwnerId);
    }

    [Fact]
    public async Task Editar_PodeMudarParaOutroApiarioDoMesmoDono()
    {
        using var f = new ApiFactory();
        var paialvo = ApiaryId(f, "Apiário de Paialvo");

        var res = await (await f.AndreAsync())
            .PutAsJsonAsync($"/api/hives/{HiveId(f, "Alecrim")}", Corpo(paialvo, "name", "Alecrim"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var hive = (await res.Content.ReadFromJsonAsync<HiveDto>())!;
        Assert.Equal((paialvo, "Apiário de Paialvo", "Paialvo"), (hive.ApiaryId, hive.ApiaryName, hive.Location.Label));
    }

    [Fact]
    public async Task Editar_ParaUmApiarioDeOutroDono_Devolve400_MesmoParaOAdmin()
    {
        using var f = new ApiFactory();
        var id = HiveId(f, "Alecrim"); // do André
        var doSamuel = ApiaryId(f, "Apiário de Olalhas");

        await AssertErroNoApiario(await (await f.AndreAsync()).PutAsJsonAsync($"/api/hives/{id}", Corpo(doSamuel)));
        // O admin vê o apiário do Samuel, mas a colmeia mudaria de dono: também não pode.
        await AssertErroNoApiario(await (await f.AdminAsync()).PutAsJsonAsync($"/api/hives/{id}", Corpo(doSamuel)));

        Assert.Equal(ApiaryId(f, "Apiário do Nabão"), f.Query(db => db.Hives.Single(h => h.Id == id).ApiaryId));
    }

    [Fact]
    public async Task Apagar_ApagaTambemAsVisitasAsFotografiasEOsAlertas()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();
        var id = HiveId(f, "Sobreiro Velho"); // tem visitas e um alerta de vespa
        var outra = HiveId(f, "Alecrim");

        var visita = f.Query(db => db.Visits.First(v => v.HiveId == id).Id);
        var foto = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
        foto.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        Assert.Equal(HttpStatusCode.Created, (await andre.PostAsync($"/api/visits/{visita}/photos", foto)).StatusCode);
        await andre.GetAsync("/api/alerts"); // gera os alertas
        var visitasDaOutra = f.Query(db => db.Visits.Count(v => v.HiveId == outra));

        Assert.Equal(HttpStatusCode.NoContent, (await andre.DeleteAsync($"/api/hives/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await andre.GetAsync($"/api/hives/{id}")).StatusCode);
        Assert.Equal(0, f.Query(db => db.Visits.Count(v => v.HiveId == id)));
        Assert.Equal(0, f.Query(db => db.Photos.Count()));
        Assert.Empty(Directory.GetFiles(f.PhotosPath));
        Assert.Equal(0, f.Query(db => db.Alerts.Count(a => a.HiveId == id)));
        Assert.Equal(visitasDaOutra, f.Query(db => db.Visits.Count(v => v.HiveId == outra)));
        Assert.Equal(1, f.Query(db => db.Alerts.Count(a => a.HiveId == outra))); // o CO₂ do Alecrim fica
    }

    // ---- Validação ----

    public static TheoryData<string, object?> Invalidos => new()
    {
        { "name", null },
        { "name", "M" },
        { "name", "   " },
        { "name", new string('a', 61) },
        { "model", null },
        { "model", "mega" },
        { "model", "Pro" }, // os valores do contrato são em minúsculas
        { "apiaryId", null },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task CampoInvalido_Devolve400ComOErroNesseCampo_AoCriarEAoEditar(string campo, object? valor)
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();
        var corpo = Corpo(ApiaryId(f, "Apiário do Nabão"), campo, valor);

        HttpResponseMessage[] respostas =
        [
            await andre.PostAsJsonAsync("/api/hives", corpo),
            await andre.PutAsJsonAsync($"/api/hives/{HiveId(f, "Alecrim")}", corpo),
        ];

        foreach (var res in respostas)
        {
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var errors = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
            Assert.Equal([campo], errors.EnumerateObject().Select(e => e.Name));
        }
        Assert.Equal(6, f.Query(db => db.Hives.Count()));
    }

    [Fact]
    public async Task ValoresNoLimite_SaoAceites()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();
        var apiario = ApiaryId(f, "Apiário do Nabão");

        await CriarAsync(andre, Corpo(apiario, "name", new string('a', 60)));
        await CriarAsync(andre, Corpo(apiario, "name", "Ab"));
    }

    // ---- Histórico ----

    [Fact]
    public async Task Historico_TemSeteDias_DoMaisAntigoParaHoje()
    {
        using var f = new ApiFactory();
        var historico = (await (await f.AndreAsync())
            .GetFromJsonAsync<HistoryDto>($"/api/hives/{HiveId(f, "Alecrim")}/history"))!; // pro

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var dias = Enumerable.Range(-6, 7).Select(hoje.AddDays).ToArray();
        foreach (var serie in new[] { historico.Temperature, historico.Weight, historico.Co2 })
        {
            Assert.Equal(dias, serie.Select(r => r.Date));
            Assert.Equal(dias.Select(d => DiasDaSemana[(int)d.DayOfWeek]), serie.Select(r => r.Label));
            Assert.All(serie, r => Assert.True(r.Value > 0));
        }
        Assert.All(historico.Temperature, r => Assert.InRange(r.Value, 33, 36));
        Assert.All(historico.Co2, r => Assert.True(r.Value > 3500)); // o alerta de CO₂ mantém-se todos os dias
    }

    [Fact]
    public async Task Historico_Starter_TemCo2Vazio()
    {
        using var f = new ApiFactory();
        var historico = (await (await f.AndreAsync())
            .GetFromJsonAsync<HistoryDto>($"/api/hives/{HiveId(f, "Sobreiro Velho")}/history"))!;

        Assert.Empty(historico.Co2);
        Assert.Equal(7, historico.Weight.Length);
    }

    [Fact]
    public async Task Historico_DeUmaColmeiaNova_SoTemDadosDeHoje()
    {
        using var f = new ApiFactory();
        var andre = await f.AndreAsync();
        var hive = await CriarAsync(andre, Corpo(ApiaryId(f, "Apiário do Nabão")));

        var historico = (await andre.GetFromJsonAsync<HistoryDto>($"/api/hives/{hive.Id}/history"))!;

        Assert.All(historico.Temperature[..6], r => Assert.Equal(0, r.Value)); // 0 = sem dados (contrato)
        Assert.True(historico.Temperature[6].Value > 0);
    }
}
