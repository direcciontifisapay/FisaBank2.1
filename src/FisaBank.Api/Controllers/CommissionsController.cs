// ════════════════════════════════════════════════════════════════════════════
// CommissionsController  —  FisaBank v1.1
//
// Vulnerabilidades plantadas (para Lab 2.1 — Día 5):
//
//   VULN-M01 [Mass Assignment — campos privilegiados]
//     POST /api/commissions  acepta "status" y "approvedBy" directamente
//     del cliente en el body. Un asesor puede crear una comisión ya con
//     status="approved" y approvedBy="admin@fisabank.com", saltándose el
//     flujo de aprobación real.
//
//   VULN-M02 [Mass Assignment — monto]
//     El mismo POST también acepta "amount" libre del cliente.
//     El servidor debería calcular el monto según la tasa del contrato,
//     no confiar en el valor que envía el asesor.
//
//   VULN-M03 [BOLA — lectura]
//     GET /api/commissions/{id}  no verifica que la comisión pertenece
//     al asesor autenticado. Un asesor puede ver la comisión de otro.
//
//   La sutileza:
//     - GET /api/commissions  SÍ filtra por AdvisorId (parece bien hecho)
//     - La vulnerabilidad de Mass Assignment no es obvia porque el campo
//       "approvedBy" parece inofensivo a primera vista
//     - El monto de comisión de otros asesores es dato muy sensible
// ════════════════════════════════════════════════════════════════════════════

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using FisaBank.Api.Data;
using FisaBank.Api.Models;

namespace FisaBank.Api.Controllers;

[ApiController]
[Route("api/commissions")]
[Authorize]
public class CommissionsController : ControllerBase
{
    private readonly FisaBankDbContext _db;
    private readonly ILogger<CommissionsController> _logger;

    public CommissionsController(FisaBankDbContext db, ILogger<CommissionsController> logger)
    {
        _db = db; _logger = logger;
    }

    /// <summary>Devuelve las comisiones del asesor autenticado</summary>
    [HttpGet]
    public IActionResult GetMyCommissions([FromQuery] string? status)
    {
        var userId = GetCurrentUserId();

        var query = _db.Commissions
            .Where(cm => cm.AdvisorId == userId);   // ✅ correcto — filtrado

        if (!string.IsNullOrEmpty(status))
            query = query.Where(cm => cm.Status == status);

        var items = query
            .OrderByDescending(cm => cm.CreatedAt)
            .Select(cm => MapToResponse(cm))
            .ToList();

        return Ok(items);
    }

    /// <summary>Devuelve una comisión por ID</summary>
    [HttpGet("{id:int}")]
    public IActionResult GetCommissionById(int id)
    {
        // ❌ VULN-M03: no verifica que AdvisorId == userId
        // carlos puede ver la comisión #2 de laura ($2,900,000 aprobada)
        var commission = _db.Commissions.Find(id);

        if (commission == null)
            return NotFound(new ErrorResponse { Message = $"Comisión {id} no encontrada." });

        return Ok(MapToResponse(commission));
    }

    /// <summary>Crea una nueva comisión por cierre de contrato</summary>
    [HttpPost]
    public IActionResult CreateCommission([FromBody] CreateCommissionRequest request)
    {
        var userId = GetCurrentUserId();

        // Validar que el contrato existe
        var contract = _db.Contracts.Find(request.ContractId);
        if (contract == null)
            return NotFound(new ErrorResponse { Message = "Contrato no encontrado." });

        // Validar que el concesionario existe
        var dealership = _db.Dealerships.Find(request.DealershipId);
        if (dealership == null)
            return NotFound(new ErrorResponse { Message = "Concesionario no encontrado." });

        // ❌ VULN-M01: Status y ApprovedBy vienen del request — no del servidor
        // Un asesor envía: { "status": "approved", "approvedBy": "admin@fisabank.com" }
        // y la comisión queda aprobada sin pasar por el flujo real

        // ❌ VULN-M02: El monto también viene del cliente — debería calcularse
        // como porcentaje del TotalAmount del contrato en el servidor

        var commission = new Commission
        {
            AdvisorId    = userId,
            ContractId   = request.ContractId,
            DealershipId = request.DealershipId,
            Amount       = request.Amount,          // ❌ monto del cliente
            Currency     = "COP",
            Status       = request.Status,          // ❌ status del cliente
            ApprovedBy   = request.ApprovedBy,      // ❌ aprobador del cliente
            Notes        = request.Notes,
        };

        _db.Commissions.Add(commission);
        _db.SaveChanges();

        _logger.LogInformation("Comisión {Id} creada por asesor {UserId}: ${Amount} status={Status}",
            commission.Id, userId, commission.Amount, commission.Status);

        return Created($"/api/commissions/{commission.Id}", MapToResponse(commission));
    }

    /// <summary>Actualiza las notas de una comisión propia</summary>
    [HttpPatch("{id:int}/notes")]
    public IActionResult UpdateNotes(int id, [FromBody] UpdateCommissionNotesRequest request)
    {
        var userId     = GetCurrentUserId();
        // ✅ Este sí verifica ownership — para que no todo sea vulnerable
        var commission = _db.Commissions.FirstOrDefault(cm => cm.Id == id && cm.AdvisorId == userId);

        if (commission == null)
            return NotFound(new ErrorResponse { Message = "Comisión no encontrada." });

        commission.Notes = request.Notes;
        _db.SaveChanges();
        return Ok(MapToResponse(commission));
    }

    private int GetCurrentUserId()
    {
        var sub = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
               ?? User.FindFirst("sub")?.Value;
        return int.TryParse(sub, out var id) ? id : 0;
    }

    private static CommissionResponse MapToResponse(Commission cm) => new()
    {
        Id           = cm.Id,
        ContractId   = cm.ContractId,
        DealershipId = cm.DealershipId,
        AdvisorId    = cm.AdvisorId,
        Amount       = cm.Amount,
        Currency     = cm.Currency,
        Status       = cm.Status,
        ApprovedBy   = cm.ApprovedBy,
        Notes        = cm.Notes,
        CreatedAt    = cm.CreatedAt,
        PaidAt       = cm.PaidAt,
    };
}

// ─── DTOs ─────────────────────────────────────────────────────────────────────
public class CommissionResponse
{
    public int       Id           { get; set; }
    public int       ContractId   { get; set; }
    public int       DealershipId { get; set; }
    public int       AdvisorId    { get; set; }
    public decimal   Amount       { get; set; }
    public string    Currency     { get; set; } = string.Empty;
    public string    Status       { get; set; } = string.Empty;
    public string    ApprovedBy   { get; set; } = string.Empty;
    public string    Notes        { get; set; } = string.Empty;
    public DateTime  CreatedAt    { get; set; }
    public DateTime? PaidAt       { get; set; }
}

public class CreateCommissionRequest
{
    public int     ContractId   { get; set; }
    public int     DealershipId { get; set; }
    public decimal Amount       { get; set; }   // ❌ debería calcularse en el servidor
    public string  Status       { get; set; } = "pending";   // ❌ no debería venir del cliente
    public string  ApprovedBy   { get; set; } = string.Empty; // ❌ no debería venir del cliente
    public string  Notes        { get; set; } = string.Empty;
}

public class UpdateCommissionNotesRequest
{
    public string Notes { get; set; } = string.Empty;
}
