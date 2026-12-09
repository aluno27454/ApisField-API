using ApisField.Api.Auth;
using ApisField.Api.Data;
using ApisField.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ApisField.Api.Controllers;

/// <summary>Apiários. Cada utilizador só vê e altera os seus; o admin, todos. Os alheios dão 404 (contrato).</summary>
[ApiController]
[Route("api/apiaries")]
public class ApiariesController(AppDbContext db) : ControllerBase
{
    /// <summary>Os apiários que o utilizador pode ver, com as colmeias (para o número e o estado).</summary>
    private IQueryable<Apiary> Apiaries => db.Apiaries.Include(a => a.Hives).VisibleTo(User);

    /// <summary>GET /api/apiaries</summary>
    /// <returns>200 com os apiários do utilizador (todos, para o admin), por ordem de registo.</returns>
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var apiaries = await Apiaries.OrderBy(a => a.Id).ToListAsync();
        var now = DateTime.UtcNow;
        return Ok(apiaries.Select(a => ApiaryResponse.From(a, now)));
    }

    /// <summary>GET /api/apiaries/{id}</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var apiary = await Apiaries.SingleOrDefaultAsync(a => a.Id == id);
        return apiary is null ? NotFound() : Ok(ApiaryResponse.From(apiary, DateTime.UtcNow));
    }

    /// <summary>POST /api/apiaries. O apiário fica do utilizador que o cria.</summary>
    /// <returns>201 com o apiário, ainda sem colmeias; 400 se os dados forem inválidos.</returns>
    [HttpPost]
    public async Task<IActionResult> Create(ApiaryRequest req)
    {
        var apiary = new Apiary { Name = req.Name!, OwnerId = User.UserId() };
        req.ApplyTo(apiary);
        db.Apiaries.Add(apiary);
        await db.SaveChangesAsync();
        return Created($"/api/apiaries/{apiary.Id}", ApiaryResponse.From(apiary, DateTime.UtcNow));
    }

    /// <summary>PUT /api/apiaries/{id}. O dono não muda. As colmeias passam a mostrar as coordenadas novas.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ApiaryRequest req)
    {
        var apiary = await Apiaries.SingleOrDefaultAsync(a => a.Id == id);
        if (apiary is null) return NotFound();

        req.ApplyTo(apiary);
        await db.SaveChangesAsync();
        return Ok(ApiaryResponse.From(apiary, DateTime.UtcNow));
    }

    /// <summary>DELETE /api/apiaries/{id}</summary>
    /// <returns>204; 409 se o apiário ainda tiver colmeias (apagam-se ou mudam-se de apiário primeiro).</returns>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var apiary = await Apiaries.SingleOrDefaultAsync(a => a.Id == id);
        if (apiary is null) return NotFound();
        if (apiary.Hives.Count > 0) return HasHives();

        db.Apiaries.Remove(apiary);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Uma colmeia criada neste apiário entre a leitura e o DELETE: a chave estrangeira recusa-o (AppDbContext).
            return HasHives();
        }
        return NoContent();
    }

    private ObjectResult HasHives() => Problem(statusCode: StatusCodes.Status409Conflict,
        title: "O apiário tem colmeias. Apague-as ou mude-as para outro apiário primeiro.");
}
