using System.Security.Claims;
using ApisField.Api.Data;

namespace ApisField.Api.Auth;

/// <summary>Filtros de acesso: limitam uma consulta ao que o utilizador pode ver.</summary>
/// <remarks>
/// Ficam num só sítio para nenhuma rota se esquecer deles. Como o que é de outro utilizador nem sequer sai
/// da consulta, a resposta é um 404 igual ao de um registo que não existe (contrato).
/// </remarks>
public static class AccessExtensions
{
    /// <summary>Os apiários do utilizador, ou todos se for admin.</summary>
    public static IQueryable<Apiary> VisibleTo(this IQueryable<Apiary> apiaries, ClaimsPrincipal principal)
    {
        if (principal.IsAdmin()) return apiaries;
        var userId = principal.UserId();
        return apiaries.Where(a => a.OwnerId == userId);
    }

    /// <summary>As colmeias do utilizador (as dos seus apiários), ou todas se for admin.</summary>
    public static IQueryable<Hive> VisibleTo(this IQueryable<Hive> hives, ClaimsPrincipal principal)
    {
        if (principal.IsAdmin()) return hives;
        var userId = principal.UserId();
        return hives.Where(h => h.Apiary!.OwnerId == userId);
    }

    /// <summary>As visitas às colmeias do utilizador, ou todas se for admin.</summary>
    public static IQueryable<Visit> VisibleTo(this IQueryable<Visit> visits, ClaimsPrincipal principal)
    {
        if (principal.IsAdmin()) return visits;
        var userId = principal.UserId();
        return visits.Where(v => v.Hive!.Apiary!.OwnerId == userId);
    }

    /// <summary>Os alertas das colmeias do utilizador, ou todos se for admin.</summary>
    public static IQueryable<Alert> VisibleTo(this IQueryable<Alert> alerts, ClaimsPrincipal principal)
    {
        if (principal.IsAdmin()) return alerts;
        var userId = principal.UserId();
        return alerts.Where(a => a.Hive!.Apiary!.OwnerId == userId);
    }

    /// <summary>As fotografias das visitas às colmeias do utilizador, ou todas se for admin.</summary>
    public static IQueryable<Photo> VisibleTo(this IQueryable<Photo> photos, ClaimsPrincipal principal)
    {
        if (principal.IsAdmin()) return photos;
        var userId = principal.UserId();
        return photos.Where(p => p.Visit!.Hive!.Apiary!.OwnerId == userId);
    }
}
