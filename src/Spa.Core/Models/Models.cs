namespace Spa.Core.Models;

public record Customer(long Id, string Name, string Phone, DateTime? Birthday, string SkinNote, string Allergy, string Note,
    string? CardNo, long? TierId, string? TierName, int Points);
public record Staff(long Id, string Name, string Phone, string Role, string? Username, int BaseSalary, bool Active);
public record ServiceItem(long Id, long? CategoryId, string Name, int Minutes, int Price, int BufferMinutes, bool Active);
public record Product(long Id, string Code, string Name, string Kind, int Cost, int Price, string Unit, double MinStock, bool Active, double Stock);
public record Tier(long Id, string Name, long MinSpend, double ServiceDiscountPct, double ProductDiscountPct, double PointRatePct, string Perks, string Color);
public record BirthdayItem(Customer Customer, DateTime Next, int DaysLeft, bool Contacted);
