// ════════════════════════════════════════════════════════════════════════════
// FisaBankDbContext — PATCH v1.1
//
// INSTRUCCIONES DE INTEGRACIÓN:
//   1. Reemplazar el contenido de Data/FisaBankDbContext.cs con este archivo.
//   2. Eliminar fisabank.db si existe (el seed recrea la DB con los datos nuevos).
//   3. dotnet run — el seed corre automáticamente.
// ════════════════════════════════════════════════════════════════════════════

using Microsoft.EntityFrameworkCore;
using FisaBank.Api.Models;

namespace FisaBank.Api.Data;

public class FisaBankDbContext : DbContext
{
    public FisaBankDbContext(DbContextOptions<FisaBankDbContext> options) : base(options) { }

    // ── DbSets originales ──────────────────────────────────────────────────
    public DbSet<User>         Users         => Set<User>();
    public DbSet<Payment>      Payments      => Set<Payment>();
    public DbSet<AuditLog>     AuditLogs     => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    // ── DbSets nuevos v1.1 ─────────────────────────────────────────────────
    public DbSet<Dealership>  Dealerships  => Set<Dealership>();
    public DbSet<Contract>    Contracts    => Set<Contract>();
    public DbSet<Commission>  Commissions  => Set<Commission>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // ── Relaciones originales ──────────────────────────────────────────
        mb.Entity<Payment>()
            .HasOne(p => p.Owner).WithMany(u => u.Payments)
            .HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Cascade);

        mb.Entity<RefreshToken>()
            .HasOne(r => r.User).WithMany(u => u.RefreshTokens)
            .HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);

        // ── Relaciones nuevas v1.1 ─────────────────────────────────────────
        mb.Entity<Contract>()
            .HasOne(c => c.Owner).WithMany()
            .HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<Contract>()
            .HasOne(c => c.Dealership).WithMany(d => d.Contracts)
            .HasForeignKey(c => c.DealershipId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<Commission>()
            .HasOne(cm => cm.Advisor).WithMany()
            .HasForeignKey(cm => cm.AdvisorId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<Commission>()
            .HasOne(cm => cm.Contract).WithMany(c => c.Commissions)
            .HasForeignKey(cm => cm.ContractId).OnDelete(DeleteBehavior.Restrict);

        mb.Entity<Commission>()
            .HasOne(cm => cm.Dealership).WithMany(d => d.Commissions)
            .HasForeignKey(cm => cm.DealershipId).OnDelete(DeleteBehavior.Restrict);

        // ── Columnas decimales (SQLite) ─────────────────────────────────────
        mb.Entity<User>().Property(u => u.AccountBalance).HasColumnType("TEXT");
        mb.Entity<Payment>().Property(p => p.Amount).HasColumnType("TEXT");
        mb.Entity<Contract>().Property(c => c.TotalAmount).HasColumnType("TEXT");
        mb.Entity<Contract>().Property(c => c.MonthlyQuota).HasColumnType("TEXT");
        mb.Entity<Contract>().Property(c => c.InterestRate).HasColumnType("TEXT");
        mb.Entity<Commission>().Property(cm => cm.Amount).HasColumnType("TEXT");
        mb.Entity<Dealership>().Property(d => d.CreditLimit).HasColumnType("TEXT");
    }
}

// ════════════════════════════════════════════════════════════════════════════
// Seed  —  Datos TFSCO para laboratorio Día 5
// ════════════════════════════════════════════════════════════════════════════
public static class DatabaseSeeder
{
    public static void Seed(FisaBankDbContext db)
    {
        db.Database.EnsureCreated();
        if (db.Users.Any()) return;

        // ── Usuarios ────────────────────────────────────────────────────────
        var carlos = new User
        {
            Id = 1, Email = "carlos@tfsco.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Abc123!"),
            FullName = "Carlos Méndez", SSN = "123-45-6789",
            AccountBalance = 15_000_000m, PhoneNumber = "+57 310 555 0101",
            Address = "Calle 93 # 15-32, Bogotá", IsAdmin = false,
            LastLoginAt = DateTime.UtcNow.AddDays(-2),
        };
        var laura = new User
        {
            Id = 2, Email = "laura@tfsco.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Xyz789!"),
            FullName = "Laura Jiménez", SSN = "987-65-4321",
            AccountBalance = 8_500_000m, PhoneNumber = "+57 315 555 0202",
            Address = "Carrera 11 # 82-45, Bogotá", IsAdmin = false,
            LastLoginAt = DateTime.UtcNow.AddDays(-1),
        };
        var admin = new User
        {
            Id = 3, Email = "admin@fisabank.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@2026!"),
            FullName = "Administrador FisaBank", SSN = "000-00-0000",
            AccountBalance = 0m, PhoneNumber = "+57 300 000 0000",
            Address = "Sede Principal FisaBank", IsAdmin = true,
            LastLoginAt = DateTime.UtcNow.AddHours(-3),
        };
        db.Users.AddRange(carlos, laura, admin);

        // ── Pagos originales ────────────────────────────────────────────────
        db.Payments.AddRange(
            new Payment { Id=1, OwnerId=1, Description="Pago cuota seguro vehicular",
                Amount=450_000m, Status="completed", RecipientName="Seguros Colombia S.A.",
                RecipientAccount="COL-00123456",
                CreatedAt=DateTime.UtcNow.AddDays(-15), ProcessedAt=DateTime.UtcNow.AddDays(-15) },
            new Payment { Id=2, OwnerId=1, Description="Abono cuota Toyota Plan Mayor",
                Amount=1_200_000m, Status="completed", RecipientName="Toyota Financial Services",
                RecipientAccount="TFS-00789012",
                CreatedAt=DateTime.UtcNow.AddDays(-7), ProcessedAt=DateTime.UtcNow.AddDays(-7) },
            new Payment { Id=3, OwnerId=1, Description="Comisión vendedor independiente",
                Amount=320_000m, Status="pending", RecipientName="Andrés Reyes",
                RecipientAccount="NEQUI-3105550303", CreatedAt=DateTime.UtcNow.AddDays(-1) },
            new Payment { Id=4, OwnerId=2, Description="Pago SOAT anual",
                Amount=280_000m, Status="completed", RecipientName="Seguros del Estado",
                RecipientAccount="COL-00456789",
                CreatedAt=DateTime.UtcNow.AddDays(-30), ProcessedAt=DateTime.UtcNow.AddDays(-30) },
            new Payment { Id=5, OwnerId=2, Description="Bono incentivo trimestral",
                Amount=950_000m, Status="completed", RecipientName="Laura Jiménez",
                RecipientAccount="BAN-00654321",
                CreatedAt=DateTime.UtcNow.AddDays(-3), ProcessedAt=DateTime.UtcNow.AddDays(-3) },
            new Payment { Id=6, OwnerId=2, Description="Cuota Plan Menor Toyota",
                Amount=780_000m, Status="pending", RecipientName="Toyota Financial Services",
                RecipientAccount="TFS-00789013", CreatedAt=DateTime.UtcNow.AddHours(-4) }
        );
        db.SaveChanges();

        // ── Concesionarios ──────────────────────────────────────────────────
        var autobogota = new Dealership
        {
            Id = 1, Name = "AutoBogotá S.A.S.", NIT = "900.123.456-1",
            City = "Bogotá", Region = "Cundinamarca",
            ContactEmail = "gerencia@autobogota.com.co",
            ContactPhone = "+57 601 234 5678",
            CreditLimit = 500_000_000m, IsVerified = true, Category = "premium",
        };
        var toyotacali = new Dealership
        {
            Id = 2, Name = "Toyota del Valle S.A.", NIT = "800.456.789-2",
            City = "Cali", Region = "Valle del Cauca",
            ContactEmail = "ventas@toyotavalle.com.co",
            ContactPhone = "+57 602 345 6789",
            CreditLimit = 350_000_000m, IsVerified = true, Category = "standard",
        };
        var medellinmotor = new Dealership
        {
            Id = 3, Name = "Medellín Motors Ltda.", NIT = "811.234.567-3",
            City = "Medellín", Region = "Antioquia",
            ContactEmail = "info@medellinmotors.com",
            ContactPhone = "+57 604 456 7890",
            CreditLimit = 200_000_000m, IsVerified = false, Category = "standard",
        };
        db.Dealerships.AddRange(autobogota, toyotacali, medellinmotor);
        db.SaveChanges();

        // ── Contratos ───────────────────────────────────────────────────────
        var c1 = new Contract
        {
            Id = 1, OwnerId = carlos.Id, DealershipId = autobogota.Id,
            ContractNumber = "TFS-2026-00041", PlanType = "PlanMayor",
            VehicleModel = "Toyota Hilux 4x4 2026", VehicleVIN = "JTEBR3FJ6FK123456",
            TotalAmount = 145_000_000m, MonthlyQuota = 3_200_000m,
            TermMonths = 60, InterestRate = 1.8m,
            Status = "active", StartDate = DateTime.UtcNow.AddMonths(-8),
        };
        var c2 = new Contract
        {
            Id = 2, OwnerId = laura.Id, DealershipId = toyotacali.Id,
            ContractNumber = "TFS-2026-00067", PlanType = "PlanMenor",
            VehicleModel = "Toyota Yaris Cross 2026", VehicleVIN = "JTDKB3EU6F1234567",
            TotalAmount = 78_000_000m, MonthlyQuota = 1_850_000m,
            TermMonths = 48, InterestRate = 1.6m,
            Status = "active", StartDate = DateTime.UtcNow.AddMonths(-4),
        };
        var c3 = new Contract
        {
            Id = 3, OwnerId = laura.Id, DealershipId = autobogota.Id,
            ContractNumber = "TFS-2025-00198", PlanType = "PlanMayor",
            VehicleModel = "Toyota Fortuner 2025", VehicleVIN = "JTEBR3FJ5EK987654",
            TotalAmount = 165_000_000m, MonthlyQuota = 3_800_000m,
            TermMonths = 60, InterestRate = 1.9m,
            Status = "completed", StartDate = DateTime.UtcNow.AddYears(-5),
            EndDate = DateTime.UtcNow.AddMonths(-2),
        };
        var c4 = new Contract
        {
            Id = 4, OwnerId = carlos.Id, DealershipId = medellinmotor.Id,
            ContractNumber = "TFS-2026-00089", PlanType = "PlanMenor",
            VehicleModel = "Toyota Corolla Cross 2026", VehicleVIN = "JTDKB3EU6F9876543",
            TotalAmount = 92_000_000m, MonthlyQuota = 2_100_000m,
            TermMonths = 48, InterestRate = 1.7m,
            Status = "active", StartDate = DateTime.UtcNow.AddMonths(-2),
        };
        db.Contracts.AddRange(c1, c2, c3, c4);
        db.SaveChanges();

        // ── Comisiones ──────────────────────────────────────────────────────
        db.Commissions.AddRange(
            new Commission
            {
                Id = 1, AdvisorId = carlos.Id, ContractId = c2.Id, DealershipId = toyotacali.Id,
                Amount = 1_560_000m, Status = "paid", ApprovedBy = "admin@fisabank.com",
                Notes = "Comisión 2% sobre TotalAmount. Contrato PlanMenor cerrado.",
                PaidAt = DateTime.UtcNow.AddMonths(-3),
            },
            new Commission
            {
                Id = 2, AdvisorId = laura.Id, ContractId = c1.Id, DealershipId = autobogota.Id,
                Amount = 2_900_000m, Status = "approved", ApprovedBy = "admin@fisabank.com",
                Notes = "Comisión 2% PlanMayor. Pendiente de pago.",
            },
            new Commission
            {
                Id = 3, AdvisorId = carlos.Id, ContractId = c4.Id, DealershipId = medellinmotor.Id,
                Amount = 1_840_000m, Status = "pending", ApprovedBy = "",
                Notes = "Comisión 2% PlanMenor. En revisión por Compliance.",
            },
            new Commission
            {
                Id = 4, AdvisorId = laura.Id, ContractId = c3.Id, DealershipId = autobogota.Id,
                Amount = 3_300_000m, Status = "paid", ApprovedBy = "admin@fisabank.com",
                Notes = "Comisión cierre contrato completado 2025.",
                PaidAt = DateTime.UtcNow.AddMonths(-1),
            }
        );
        db.SaveChanges();
    }
}
