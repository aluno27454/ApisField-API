using System.ComponentModel.DataAnnotations;
using ApisField.Api.Data;

namespace ApisField.Api.Models;

// Modelos de entrada e saída dos apiários (docs/CONTRATO.md).

/// <summary>Corpo de POST /api/apiaries e de PUT /api/apiaries/{id}.</summary>
/// <remarks>
/// A latitude e a longitude são anuláveis só para se distinguir um campo em falta do valor por omissão (0),
/// que passaria como válido e poria o apiário no golfo da Guiné.
/// </remarks>
public record ApiaryRequest(
    [Required(ErrorMessage = "O nome é obrigatório.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "O nome tem de ter entre 2 e 60 caracteres.")]
    string? Name,

    [StringLength(100, ErrorMessage = "A descrição do local tem no máximo 100 caracteres.")]
    string? Label,

    [Required(ErrorMessage = "A latitude é obrigatória.")]
    [Range(-90d, 90d, ErrorMessage = "A latitude tem de estar entre -90 e 90.")]
    double? Latitude,

    [Required(ErrorMessage = "A longitude é obrigatória.")]
    [Range(-180d, 180d, ErrorMessage = "A longitude tem de estar entre -180 e 180.")]
    double? Longitude)
{
    /// <summary>Passa os dados do pedido, já validados, para a entidade.</summary>
    public void ApplyTo(Apiary apiary)
    {
        apiary.Name = Name!.Trim();
        apiary.Label = Label?.Trim() ?? "";
        apiary.Latitude = Latitude!.Value;
        apiary.Longitude = Longitude!.Value;
    }
}

/// <summary>Apiário no formato do contrato, com o número de colmeias e o pior estado entre elas.</summary>
public record ApiaryResponse(int Id, string Name, string Label, double Latitude, double Longitude, int OwnerId,
    int HiveCount, string? Status)
{
    // Do melhor para o pior: o estado do apiário é o da colmeia mais abaixo nesta lista.
    private static readonly string[] Severity = ["healthy", "offline", "warning", "danger"];

    /// <summary>Exige as colmeias carregadas (<c>Include</c>). Sem colmeias, o estado é <c>null</c>.</summary>
    public static ApiaryResponse From(Apiary a, DateTime now)
    {
        var status = a.Hives
            .Select(h => HiveResponse.StatusOf(h, now))
            .MaxBy(s => Array.IndexOf(Severity, s));
        return new(a.Id, a.Name, a.Label, a.Latitude, a.Longitude, a.OwnerId, a.Hives.Count, status);
    }
}
