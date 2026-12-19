namespace ApisField.Api.Data;

/// <summary>Dados iniciais fictícios, mas plausíveis, da região de Tomar (exemplos da Hive Box).</summary>
/// <remarks>
/// Os utilizadores coincidem com a tabela do README; as palavras-passe vêm da configuração.
/// As datas são relativas ao momento do seed, para as visitas parecerem sempre recentes.
/// </remarks>
public static class Seed
{
    /// <summary>Preenche a base de dados, se ainda estiver vazia.</summary>
    /// <remarks>
    /// Idempotente: se já existir algum utilizador, não faz nada. É isto que impede os dados
    /// de se duplicarem a cada reinício da API (coberto por <c>SeedTests</c>).
    /// Grava tudo num único <c>SaveChanges</c>, ou seja, numa só transação: ou fica tudo, ou nada.
    /// </remarks>
    /// <param name="db">Base de dados a preencher.</param>
    /// <param name="configuration">
    /// Configuração com as palavras-passe das contas iniciais: <c>Seed:AdminPassword</c> (administrador) e
    /// <c>Seed:UserPassword</c> (os dois apicultores). Não estão no código porque o repositório é público
    /// e, com elas, qualquer pessoa podia alterar os dados da API no Azure.
    /// </param>
    /// <exception cref="InvalidOperationException">Se for preciso criar as contas e faltar uma das palavras-passe.</exception>
    public static void Run(AppDbContext db, IConfiguration configuration)
    {
        if (db.Users.Any()) return;

        var adminPassword = Password(configuration, "AdminPassword");
        var userPassword = Password(configuration, "UserPassword");

        var now = DateTime.UtcNow;

        // Utilizadores (ver README).
        var admin = new User { Name = "Administrador", Email = "admin@apisfield.pt", PasswordHash = PasswordHasher.Hash(adminPassword), Role = "admin" };
        var andre = new User { Name = "André Vassalo", Email = "andre@apisfield.pt", PasswordHash = PasswordHasher.Hash(userPassword) };
        var samuel = new User { Name = "Samuel Ponte", Email = "samuel@apisfield.pt", PasswordHash = PasswordHasher.Hash(userPassword) };
        db.Users.AddRange(admin, andre, samuel);

        // Apiários: 2 do André, 1 do Samuel.
        Apiary nabao = new() { Name = "Apiário do Nabão", Label = "Margem do Nabão, Tomar", Latitude = 39.6061, Longitude = -8.4127, Owner = andre };
        Apiary paialvo = new() { Name = "Apiário de Paialvo", Label = "Paialvo", Latitude = 39.5718, Longitude = -8.4689, Owner = andre };
        Apiary olalhas = new() { Name = "Apiário de Olalhas", Label = "Olalhas", Latitude = 39.6305, Longitude = -8.3142, Owner = samuel };
        db.Apiaries.AddRange(nabao, paialvo, olalhas);

        // Colmeias: 2 em cada apiário. Os valores foram escolhidos para a app mostrar todos os estados:
        // "Sobreiro Velho" em perigo (vespa), "Alecrim" em alerta (CO₂ > 3500 ppm),
        // "Olival de Paialvo" em alerta (bateria < 20 %) e as restantes saudáveis. Assim, cada apiário do André
        // tem um estado pior diferente (Nabão em alerta, Paialvo em perigo) e o do Samuel está saudável.
        // São valores de referência: a variação simulada (HiveSimulator) nunca os faz atravessar um limiar.
        // Registadas há 90 dias, para o histórico de 7 dias vir sempre completo.
        var created = now.AddDays(-90);
        Hive[] hives =
        [
            new() { Name = "Colmeia do Nabão", Model = "pro", Apiary = nabao,
                    TempInterior = 34.8, TempExterior = 14.2, Humidity = 61, Weight = 38.4, Co2 = 1450, Battery = 82, Signal = 74, CreatedAt = created },
            new() { Name = "Sobreiro Velho", Model = "starter", Apiary = paialvo,
                    TempInterior = 35.1, TempExterior = 13.8, Humidity = 58, Weight = 41.7, Battery = 67, Signal = 55, WaspDetected = true, CreatedAt = created },
            new() { Name = "Alecrim", Model = "pro", Apiary = nabao,
                    TempInterior = 34.2, TempExterior = 12.9, Humidity = 66, Weight = 35.9, Co2 = 3820, Battery = 71, Signal = 62, CreatedAt = created },
            new() { Name = "Olival de Paialvo", Model = "starter", Apiary = paialvo,
                    TempInterior = 34.6, TempExterior = 14.5, Humidity = 59, Weight = 39.2, Battery = 15, Signal = 48, CreatedAt = created },
            new() { Name = "Carvalhal", Model = "starter", Apiary = olalhas,
                    TempInterior = 35.0, TempExterior = 12.4, Humidity = 63, Weight = 36.8, Battery = 90, Signal = 81, CreatedAt = created },
            new() { Name = "Rosmaninho", Model = "pro", Apiary = olalhas,
                    TempInterior = 34.4, TempExterior = 13.6, Humidity = 60, Weight = 42.3, Co2 = 1980, Battery = 76, Signal = 69, CreatedAt = created },
        ];
        db.Hives.AddRange(hives);

        // Visitas: feitas pelo dono da colmeia, às 10h, no apiário.
        Visit V(Hive h, int daysAgo, bool queen, string brood, string temper, string? treatment, string? notes) => new()
        {
            Hive = h, Date = now.Date.AddDays(-daysAgo).AddHours(10), QueenSeen = queen, BroodLevel = brood, Temperament = temper,
            Treatment = treatment, Notes = notes, Latitude = h.Apiary!.Latitude, Longitude = h.Apiary.Longitude, Author = h.Apiary.Owner,
        };
        Visit[] visits =
        [
            V(hives[0], 3, true, "forte", "calma", null, "Quadros de mel quase cheios."),
            V(hives[0], 17, true, "media", "calma", "Ácido oxálico", "Tratamento contra varroa."),
            V(hives[1], 2, false, "media", "nervosa", null, "Vespas asiáticas à entrada. Reduzido o alvado."),
            V(hives[1], 16, true, "forte", "calma", null, null),
            V(hives[2], 5, true, "forte", "calma", null, "Pouca ventilação; abrir a grelha."),
            V(hives[3], 9, false, "fraca", "agressiva", null, "Rainha não vista. Verificar na próxima visita."),
            V(hives[4], 4, true, "media", "calma", "Amitraz", null),
            V(hives[5], 6, true, "forte", "calma", null, "Colocada alça."),
        ];
        db.Visits.AddRange(visits);
        db.SaveChanges();
    }

    /// <summary>Lê a palavra-passe <c>Seed:{name}</c> da configuração.</summary>
    private static string Password(IConfiguration configuration, string name) =>
        configuration[$"Seed:{name}"] is { } password && !string.IsNullOrWhiteSpace(password)
            ? password
            : throw new InvalidOperationException(
                $"Falta a palavra-passe Seed:{name} das contas iniciais. Em produção define-se na variável de ambiente Seed__{name}.");
}
