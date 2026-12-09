using System.ComponentModel.DataAnnotations;
using ApisField.Api.Data;

namespace ApisField.Api.Models;

// Modelos de entrada e saída das colmeias e dos alertas (docs/CONTRATO.md).

/// <summary>Corpo de POST /api/hives e de PUT /api/hives/{id}.</summary>
/// <remarks>
/// O <see cref="ApiaryId"/> é anulável só para se distinguir um campo em falta do valor por omissão (0).
/// Que o apiário existe e é do utilizador certo vê-se no controller, porque precisa da base de dados.
/// </remarks>
public record HiveRequest(
    [Required(ErrorMessage = "O nome é obrigatório.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "O nome tem de ter entre 2 e 60 caracteres.")]
    string? Name,

    [AllowedValues("starter", "pro", ErrorMessage = "O modelo tem de ser starter ou pro.")]
    string? Model,

    [Required(ErrorMessage = "O apiário é obrigatório.")]
    int? ApiaryId)
{
    /// <summary>Passa os dados do pedido, já validados, para a entidade. Os valores dos sensores não mudam.</summary>
    public void ApplyTo(Hive hive, Apiary apiary)
    {
        hive.Name = Name!.Trim();
        hive.Model = Model!;
        hive.ApiaryId = apiary.Id;
        hive.Apiary = apiary;
    }
}

/// <summary>Localização da colmeia no formato do contrato: a do apiário onde está.</summary>
public record HiveLocation(double Latitude, double Longitude, string Label);

/// <summary>Colmeia no formato do contrato, com a leitura e o estado do instante do pedido.</summary>
public record HiveResponse(int Id, string Name, string Model, string Status, int ApiaryId, string ApiaryName,
    HiveLocation Location, HiveSensors Sensors, DateTime LastUpdate, int OwnerId)
{
    /// <summary>Lê os sensores simulados no instante <paramref name="now"/> e calcula o estado.</summary>
    /// <remarks>Exige o apiário carregado (<c>Include</c>): a localização e o dono vêm dele.</remarks>
    public static HiveResponse From(Hive h, DateTime now)
    {
        var sensors = HiveSimulator.Read(h, now);
        var a = h.Apiary!;
        return new(h.Id, h.Name, h.Model, StatusOf(h, sensors, now), a.Id, a.Name, new(a.Latitude, a.Longitude, a.Label),
            sensors, now, a.OwnerId);
    }

    /// <summary>Estado da colmeia no instante <paramref name="now"/>.</summary>
    public static string StatusOf(Hive h, DateTime now) => StatusOf(h, HiveSimulator.Read(h, now), now);

    // As leituras são simuladas no próprio instante, por isso a última leitura é sempre "agora".
    private static string StatusOf(Hive h, HiveSensors sensors, DateTime now) =>
        HiveRules.Status(HiveRules.Conditions(h.Model, sensors), lastReading: now, now);
}

/// <summary>Valor de um sensor num dia. <see cref="Value"/> 0 quer dizer sem dados (contrato).</summary>
public record SensorReading(string Label, DateOnly Date, double Value);

/// <summary>Histórico dos últimos 7 dias, do mais antigo para hoje.</summary>
public record HiveHistory(SensorReading[] Temperature, SensorReading[] Weight, SensorReading[] Co2)
{
    private static readonly string[] WeekDays = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];

    /// <summary>Um valor por dia: a leitura do meio-dia (UTC) ou, hoje antes do meio-dia, a de agora.</summary>
    /// <remarks>
    /// A temperatura é a interior, a que diz como está a colónia. Os dias antes do registo da colmeia
    /// valem 0 (sem dados). O CO₂ vem vazio no modelo starter, que não tem esse sensor.
    /// </remarks>
    public static HiveHistory From(Hive hive, DateTime now)
    {
        var days = Enumerable.Range(-6, 7).Select(i => now.Date.AddDays(i)).ToArray();

        SensorReading[] Series(Func<HiveSensors, double?> sensor) =>
        [
            .. days.Select(day =>
            {
                var noon = day.AddHours(12);
                var value = day < hive.CreatedAt.Date ? 0 : sensor(HiveSimulator.Read(hive, noon < now ? noon : now)) ?? 0;
                return new SensorReading(WeekDays[(int)day.DayOfWeek], DateOnly.FromDateTime(day), value);
            }),
        ];

        return new(Series(s => s.TempInterior), Series(s => s.Weight), hive.Model == "pro" ? Series(s => s.Co2) : []);
    }
}

/// <summary>Alerta no formato do contrato.</summary>
public record AlertResponse(int Id, int HiveId, string HiveName, string Type, string Severity, string Message,
    DateTime Timestamp, bool Read)
{
    /// <summary>Exige a colmeia carregada (<c>Include</c>).</summary>
    public static AlertResponse From(Alert a) =>
        new(a.Id, a.HiveId, a.Hive!.Name, a.Type, a.Severity, a.Message, a.Timestamp, a.Read);
}
