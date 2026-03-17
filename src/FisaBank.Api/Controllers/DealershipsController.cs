// ════════════════════════════════════════════════════════════════════════════
// DealershipsController  —  FisaBank v1.1
//
// Vulnerabilidades plantadas (para Lab 2.1 — Día 5):
//
//   VULN-D01 [BFLA — reporte financiero privilegiado]
//     GET /api/dealerships/{id}/report  devuelve el reporte financiero
//     completo de un concesionario: volumen total, tasas promedio,
//     contratos activos, comisiones pendientes. Información comercial
//     muy sensible que solo debería ver un Analyst o Admin.
//     El endpoint tiene solo [Authorize] — cualquier usuario accede.
//
//   VULN-D02 [Mass Assignment — campos de confianza]
//     POST /api/dealerships  acepta "isVerified" y "creditLimit"
//     directamente del cliente. Un usuario podría registrar un
//     concesionario nuevo ya con IsVerified=true y CreditLimit=999_000_000m
//     sin pasar por el proceso de revisión de Compliance de TFS.
//
//   La sutileza:
//     - El reporte parece "público" porque el endpoint es GET sin ID de usuario
//     - IsVerified parece un bool inofensivo — pero habilita acceso a crédito
//     - CreditLimit es dinero real — $999M de cupo de crédito fabricado
// ════════════════════════════════════════════════════════════════════════════

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using FisaBank.Api.Data;
using FisaBank.Api.Models;

namespace FisaBank.Api.Controllers;

[ApiController]
[Route("api/dealerships")]
[Authorize]
public class DealershipsController : ControllerBase
{
    private readonly FisaBankDbContext _db;
    private readonly ILogger<DealershipsController> _logger;

    public DealershipsController(FisaBankDbContext db, ILogger<DealershipsController> logger)
    {
        _db = db; _logger = logger;
    }

    /// <summary>Lista concesionarios verificados (directorio público de la red TFS)</summary>
    [HttpGet]
    public IActionResult GetDealerships([FromQuery] string? city, [FromQuery] string? category)
    {
        var query = _db.Dealerships.Where(d => d.IsVerified);  // ✅ solo verificados en el directorio

        if (!string.IsNullOrEmpty(city))     query = query.Where(d => d.City     == city);
        if (!string.IsNullOrEmpty(category)) query = query.Where(d => d.Category == category);

        var items = query
            .OrderBy(d => d.Name)
            .Select(d => new DealershipPublicResponse
            {
                Id           = d.Id,
                Name         = d.Name,
                City         = d.City,
                Region       = d.Region,
                ContactEmail = d.ContactEmail,
                ContactPhone = d.ContactPhone,
                Category     = d.Category,
            })
            .ToList();

        return Ok(items);
    }

    /// <summary>Detalle de un concesionario</summary>
    [HttpGet("{id:int}")]
    public IActionResult GetDealershipById(int id)
    {
        var dealership = _db.Dealerships.Find(id);
        if (dealership == null)
            return NotFound(new ErrorResponse { Message = "Concesionario no encontrado." });

        // Solo datos básicos — sin CreditLimit ni campos financieros
        return Ok(new DealershipPublicResponse
        {
            Id           = dealership.Id,
            Name         = dealership.Name,
            City         = dealership.City,
            Region       = dealership.Region,
            ContactEmail = dealership.ContactEmail,
            ContactPhone = dealership.ContactPhone,
            Category     = dealership.Category,
        });
    }

    /// <summary>Reporte financiero del concesionario — resumen de contratos y comisiones</summary>
    [HttpGet("{id:int}/report")]
    // ❌ VULN-D01: solo [Authorize] heredado del controlador — cualquier usuario accede
    // Debería ser: [Authorize(Roles = "Admin,Analyst")]
    // El reporte incluye: CreditLimit, volumen, contratos activos, comisiones pendientes
    public IActionResult GetDealershipReport(int id)
    {
        var dealership = _db.Dealerships.Find(id);
        if (dealership == null)
            return NotFound(new ErrorResponse { Message = "Concesionario no encontrado." });

        var contracts  = _db.Contracts.Where(c => c.DealershipId == id).ToList();
        var commissions= _db.Commissions.Where(cm => cm.DealershipId == id).ToList();

        return Ok(new DealershipReportResponse
        {
            DealershipId      = dealership.Id,
            Name              = dealership.Name,
            NIT               = dealership.NIT,
            IsVerified        = dealership.IsVerified,
            CreditLimit       = dealership.CreditLimit,      // dato financiero muy sensible
            Category          = dealership.Category,
            TotalContracts    = contracts.Count,
            ActiveContracts   = contracts.Count(c => c.Status == "active"),
            TotalVolume       = contracts.Sum(c => c.TotalAmount),
            AverageRate       = contracts.Any() ? contracts.Average(c => c.InterestRate) : 0,
            TotalCommissions  = commissions.Sum(cm => cm.Amount),
            PendingCommissions= commissions.Where(cm => cm.Status == "pending").Sum(cm => cm.Amount),
        });
    }

    /// <summary>Registra un nuevo concesionario en la red TFS</summary>
    [HttpPost]
    public IActionResult CreateDealership([FromBody] CreateDealershipRequest request)
    {
        if (_db.Dealerships.Any(d => d.NIT == request.NIT))
            return Conflict(new ErrorResponse { Message = "Ya existe un concesionario con ese NIT." });

        // ❌ VULN-D02: IsVerified y CreditLimit vienen del request sin validación
        // Atacante envía: { "isVerified": true, "creditLimit": 999000000 }
        // → concesionario auto-verificado con $999M de cupo sin revisión de Compliance
        var dealership = new Dealership
        {
            Name         = request.Name,
            NIT          = request.NIT,
            City         = request.City,
            Region       = request.Region,
            ContactEmail = request.ContactEmail,
            ContactPhone = request.ContactPhone,
            CreditLimit  = request.CreditLimit,    // ❌ cupo del cliente
            IsVerified   = request.IsVerified,     // ❌ verificación del cliente
            Category     = request.Category,
        };

        _db.Dealerships.Add(dealership);
        _db.SaveChanges();

        _logger.LogInformation("Concesionario {Id} '{Name}' creado. IsVerified={V} CreditLimit={CL}",
            dealership.Id, dealership.Name, dealership.IsVerified, dealership.CreditLimit);

        return Created($"/api/dealerships/{dealership.Id}", new DealershipPublicResponse
        {
            Id = dealership.Id, Name = dealership.Name,
            City = dealership.City, Region = dealership.Region,
            ContactEmail = dealership.ContactEmail, ContactPhone = dealership.ContactPhone,
            Category = dealership.Category,
        });
    }

    private int GetCurrentUserId()
    {
        var sub = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
               ?? User.FindFirst("sub")?.Value;
        return int.TryParse(sub, out var id) ? id : 0;
    }
}

// ─── DTOs ─────────────────────────────────────────────────────────────────────
public class DealershipPublicResponse
{
    public int    Id           { get; set; }
    public string Name         { get; set; } = string.Empty;
    public string City         { get; set; } = string.Empty;
    public string Region       { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;
    public string ContactPhone { get; set; } = string.Empty;
    public string Category     { get; set; } = string.Empty;
}

public class DealershipReportResponse
{
    public int     DealershipId       { get; set; }
    public string  Name               { get; set; } = string.Empty;
    public string  NIT                { get; set; } = string.Empty;
    public bool    IsVerified         { get; set; }
    public decimal CreditLimit        { get; set; }
    public string  Category           { get; set; } = string.Empty;
    public int     TotalContracts     { get; set; }
    public int     ActiveContracts    { get; set; }
    public decimal TotalVolume        { get; set; }
    public decimal AverageRate        { get; set; }
    public decimal TotalCommissions   { get; set; }
    public decimal PendingCommissions { get; set; }
}

public class CreateDealershipRequest
{
    public string  Name         { get; set; } = string.Empty;
    public string  NIT          { get; set; } = string.Empty;
    public string  City         { get; set; } = string.Empty;
    public string  Region       { get; set; } = string.Empty;
    public string  ContactEmail { get; set; } = string.Empty;
    public string  ContactPhone { get; set; } = string.Empty;
    public decimal CreditLimit  { get; set; } = 0m;    // ❌ aceptado del cliente
    public bool    IsVerified   { get; set; } = false; // ❌ aceptado del cliente
    public string  Category     { get; set; } = "standard";
}
