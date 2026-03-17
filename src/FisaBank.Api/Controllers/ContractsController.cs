// ════════════════════════════════════════════════════════════════════════════
// ContractsController  —  FisaBank v1.1
//
// Vulnerabilidades plantadas (para Lab 2.1 — Día 5):
//
//   VULN-C01 [BOLA — lectura]
//     GET /api/contracts/{id}  no verifica que el contrato pertenece al
//     usuario autenticado. Cualquier usuario puede leer el contrato de otro
//     con solo adivinar/enumerar el ID numérico.
//
//   VULN-C02 [BOLA — escritura]
//     PATCH /api/contracts/{id}/status  actualiza el estado de un contrato
//     sin verificar ownership. Un asesor puede cancelar o marcar como
//     "defaulted" el contrato de otro cliente.
//
//   La vulnerabilidad es más sutil que en v1 porque:
//     - GET /api/contracts  SÍ filtra por OwnerId (parece correcto)
//     - Solo el endpoint individual /{id} y el PATCH fallan
//     - El contrato devuelve VehicleVIN e InterestRate — datos muy sensibles
// ════════════════════════════════════════════════════════════════════════════

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using FisaBank.Api.Data;
using FisaBank.Api.Models;

namespace FisaBank.Api.Controllers;

[ApiController]
[Route("api/contracts")]
[Authorize]
public class ContractsController : ControllerBase
{
    private readonly FisaBankDbContext _db;
    private readonly ILogger<ContractsController> _logger;

    public ContractsController(FisaBankDbContext db, ILogger<ContractsController> logger)
    {
        _db = db; _logger = logger;
    }

    /// <summary>Devuelve los contratos del usuario autenticado</summary>
    [HttpGet]
    public IActionResult GetMyContracts([FromQuery] string? status, [FromQuery] string? planType)
    {
        var userId = GetCurrentUserId();

        var query = _db.Contracts
            .Where(c => c.OwnerId == userId);   // ✅ correcto — filtrado por owner

        if (!string.IsNullOrEmpty(status))   query = query.Where(c => c.Status   == status);
        if (!string.IsNullOrEmpty(planType)) query = query.Where(c => c.PlanType == planType);

        var contracts = query
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => MapToResponse(c))
            .ToList();

        return Ok(contracts);
    }

    /// <summary>Devuelve un contrato por ID</summary>
    [HttpGet("{id:int}")]
    public IActionResult GetContractById(int id)
    {
        // ❌ VULN-C01: busca por ID sin verificar que OwnerId == userId
        // El resultado: laura puede leer TFS-2026-00041 de carlos (VIN, tasa, cuota)
        var contract = _db.Contracts.Find(id);

        if (contract == null)
            return NotFound(new ErrorResponse { Message = $"Contrato {id} no encontrado." });

        return Ok(MapToResponse(contract));
    }

    /// <summary>Actualiza el estado de un contrato</summary>
    [HttpPatch("{id:int}/status")]
    public IActionResult UpdateContractStatus(int id, [FromBody] UpdateContractStatusRequest request)
    {
        // ❌ VULN-C02: busca por ID sin verificar ownership
        // Un asesor puede poner "cancelled" o "defaulted" en el contrato de otro
        var contract = _db.Contracts.Find(id);

        if (contract == null)
            return NotFound(new ErrorResponse { Message = $"Contrato {id} no encontrado." });

        var allowedStatuses = new[] { "active", "completed", "defaulted", "cancelled" };
        if (!allowedStatuses.Contains(request.Status))
            return BadRequest(new ErrorResponse { Message = "Estado de contrato inválido." });

        var previousStatus = contract.Status;
        contract.Status = request.Status;

        if (request.Status == "completed")
            contract.EndDate = DateTime.UtcNow;

        _db.SaveChanges();
        _logger.LogInformation("Contrato {Id} actualizado: {Prev} → {New}", id, previousStatus, request.Status);

        return Ok(MapToResponse(contract));
    }

    /// <summary>Devuelve el resumen financiero de un contrato</summary>
    [HttpGet("{id:int}/summary")]
    public IActionResult GetContractSummary(int id)
    {
        // ❌ VULN-C01 también aplica aquí — sin ownership check
        var contract = _db.Contracts.Find(id);

        if (contract == null)
            return NotFound(new ErrorResponse { Message = $"Contrato {id} no encontrado." });

        var monthsPaid = (int)Math.Floor((DateTime.UtcNow - contract.StartDate).TotalDays / 30);
        var paidAmount = contract.MonthlyQuota * Math.Min(monthsPaid, contract.TermMonths);
        var remaining  = contract.TotalAmount - paidAmount;

        return Ok(new
        {
            ContractNumber = contract.ContractNumber,
            PlanType       = contract.PlanType,
            VehicleModel   = contract.VehicleModel,
            TotalAmount    = contract.TotalAmount,
            PaidAmount     = paidAmount,
            RemainingAmount= remaining,
            MonthsPaid     = monthsPaid,
            TermMonths     = contract.TermMonths,
            MonthlyQuota   = contract.MonthlyQuota,
            InterestRate   = contract.InterestRate,   // tasa expuesta — dato sensible
            Status         = contract.Status,
        });
    }

    private int GetCurrentUserId()
    {
        var sub = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
               ?? User.FindFirst("sub")?.Value;
        return int.TryParse(sub, out var id) ? id : 0;
    }

    private static ContractResponse MapToResponse(Contract c) => new()
    {
        Id             = c.Id,
        ContractNumber = c.ContractNumber,
        PlanType       = c.PlanType,
        VehicleModel   = c.VehicleModel,
        VehicleVIN     = c.VehicleVIN,       // dato sensible expuesto via BOLA
        TotalAmount    = c.TotalAmount,
        MonthlyQuota   = c.MonthlyQuota,
        TermMonths     = c.TermMonths,
        InterestRate   = c.InterestRate,
        Status         = c.Status,
        StartDate      = c.StartDate,
        EndDate        = c.EndDate,
        DealershipId   = c.DealershipId,
        OwnerId        = c.OwnerId,          // expone el ID del dueño real
    };
}

// ─── DTOs ─────────────────────────────────────────────────────────────────────
public class ContractResponse
{
    public int       Id             { get; set; }
    public string    ContractNumber { get; set; } = string.Empty;
    public string    PlanType       { get; set; } = string.Empty;
    public string    VehicleModel   { get; set; } = string.Empty;
    public string    VehicleVIN     { get; set; } = string.Empty;
    public decimal   TotalAmount    { get; set; }
    public decimal   MonthlyQuota   { get; set; }
    public int       TermMonths     { get; set; }
    public decimal   InterestRate   { get; set; }
    public string    Status         { get; set; } = string.Empty;
    public DateTime  StartDate      { get; set; }
    public DateTime? EndDate        { get; set; }
    public int       DealershipId   { get; set; }
    public int       OwnerId        { get; set; }
}

public class UpdateContractStatusRequest
{
    public string Status { get; set; } = string.Empty;
}
