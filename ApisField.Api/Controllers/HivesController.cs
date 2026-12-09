using ApisField.Api.Auth;
using ApisField.Api.Data;
using ApisField.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ApisField.Api.Controllers;

/// <summary>Colmeias. Cada utilizador só vê e altera as dos seus apiários; o admin, todas. As alheias dão 404 (contrato).</summary>
[ApiController]
[Route("api/hives")]
public class HivesController(AppDbContext db, PhotoStore store) : ControllerBase
{
    /// <summary>As colmeias que o utilizador pode ver, com o apiário (de onde vêm a localização e o dono).</summary>
    private IQueryable<Hive> Hives => db.Hives.Include(h => h.Apiary).VisibleTo(User);

    /// <summary>GET /api/hives?apiaryId=</summary>
    /// <param name="apiaryId">Opcional: só as colmeias deste apiário.</param>
    /// <returns>200 com as colmeias do utilizador (todas, para o admin), por ordem de registo; 404 se o apiário não for visível.</returns>
    [HttpGet]
    public async Task<IActionResult> List(int? apiaryId)
    {
        var hives = Hives;
        if (apiaryId is not null)
        {
            if (!await db.Apiaries.VisibleTo(User).AnyAsync(a => a.Id == apiaryId)) return NotFound();
            hives = hives.Where(h => h.ApiaryId == apiaryId);
        }

        var list = await hives.OrderBy(h => h.Id).ToListAsync();
        var now = DateTime.UtcNow;
        return Ok(list.Select(h => HiveResponse.From(h, now)));
    }

    /// <summary>GET /api/hives/{id}</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var hive = await Hives.SingleOrDefaultAsync(h => h.Id == id);
        return hive is null ? NotFound() : Ok(HiveResponse.From(hive, DateTime.UtcNow));
    }

    /// <summary>GET /api/hives/{id}/history</summary>
    /// <returns>200 com a temperatura interior, o peso e (só no Pro) o CO₂ dos últimos 7 dias.</returns>
    [HttpGet("{id:int}/history")]
    public async Task<IActionResult> History(int id)
    {
        var hive = await Hives.SingleOrDefaultAsync(h => h.Id == id);
        return hive is null ? NotFound() : Ok(HiveHistory.From(hive, DateTime.UtcNow));
    }

    /// <summary>POST /api/hives. A colmeia fica do dono do apiário (o próprio utilizador, salvo se for o admin).</summary>
    /// <returns>201 com a colmeia; 400 se os dados forem inválidos ou o apiário não for do utilizador.</returns>
    [HttpPost]
    public async Task<IActionResult> Create(HiveRequest req)
    {
        var apiary = await db.Apiaries.VisibleTo(User).SingleOrDefaultAsync(a => a.Id == req.ApiaryId);
        if (apiary is null) return InvalidApiary();

        var now = DateTime.UtcNow;
        // Name é "required" na entidade; o ApplyTo preenche tudo o resto. Os sensores ficam com os valores
        // de referência de uma colmeia nova (ver Hive).
        var hive = new Hive { Name = req.Name!, CreatedAt = now };
        req.ApplyTo(hive, apiary);
        db.Hives.Add(hive);
        await db.SaveChangesAsync();
        return Created($"/api/hives/{hive.Id}", HiveResponse.From(hive, now));
    }

    /// <summary>PUT /api/hives/{id}. Pode mudar de apiário, mas só para outro do mesmo dono.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, HiveRequest req)
    {
        var hive = await Hives.SingleOrDefaultAsync(h => h.Id == id);
        if (hive is null) return NotFound();

        // Mesmo o admin, que vê todos os apiários, não pode passar a colmeia para outro dono.
        var apiary = await db.Apiaries.VisibleTo(User).SingleOrDefaultAsync(a => a.Id == req.ApiaryId);
        if (apiary is null || apiary.OwnerId != hive.Apiary!.OwnerId) return InvalidApiary();

        req.ApplyTo(hive, apiary);
        await db.SaveChangesAsync();
        return Ok(HiveResponse.From(hive, DateTime.UtcNow));
    }

    /// <summary>DELETE /api/hives/{id}. Apaga também as visitas, as fotografias e os alertas (contrato).</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var hive = await Hives.SingleOrDefaultAsync(h => h.Id == id);
        if (hive is null) return NotFound();

        // Os registos desaparecem em cascata na base de dados, mas os ficheiros não: guardam-se os nomes antes.
        var files = await db.Photos.Where(p => p.Visit!.HiveId == id).Select(p => p.FileName).ToListAsync();
        db.Hives.Remove(hive);
        await db.SaveChangesAsync();
        store.Delete(files);
        return NoContent();
    }

    /// <summary>
    /// 400 no campo <c>apiaryId</c>. É a mesma resposta para um apiário que não existe e para um de outro
    /// utilizador, para não revelar que este existe.
    /// </summary>
    private IActionResult InvalidApiary()
    {
        ModelState.AddModelError(nameof(HiveRequest.ApiaryId), "O apiário não existe ou não é seu.");
        return ValidationProblem(ModelState);
    }
}
