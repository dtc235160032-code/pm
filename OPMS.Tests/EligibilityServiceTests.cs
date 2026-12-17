using OPMS.Models;
using OPMS.Services;
using Xunit;

namespace OPMS.Tests;

/// <summary>Unit test thuần (không cần CSDL) cho quy tắc điều kiện bán trực tuyến.</summary>
public class EligibilityServiceTests
{
    private readonly EligibilityService _svc = new();

    [Fact]
    public void Otc_active_online_is_allowed()
    {
        var m = new Medicine { IsActive = true, OnlineSaleAllowed = true, IsPrescription = false };
        Assert.True(_svc.Check(m).Allowed);
        Assert.True(m.CanOrderOnline);
    }

    [Fact]
    public void Prescription_drug_is_blocked_even_if_online_flag_is_on()
    {
        var m = new Medicine { IsActive = true, OnlineSaleAllowed = true, IsPrescription = true };
        var r = _svc.Check(m);
        Assert.False(r.Allowed);
        Assert.False(m.CanOrderOnline);
    }

    [Fact]
    public void Inactive_drug_is_blocked()
    {
        var m = new Medicine { IsActive = false, OnlineSaleAllowed = true, IsPrescription = false };
        Assert.False(_svc.Check(m).Allowed);
    }

    [Fact]
    public void Drug_without_online_permission_is_blocked()
    {
        var m = new Medicine { IsActive = true, OnlineSaleAllowed = false, IsPrescription = false };
        Assert.False(_svc.Check(m).Allowed);
    }

    [Fact]
    public void Available_quantity_is_onhand_minus_reserved()
    {
        var i = new Inventory { QuantityOnHand = 20, QuantityReserved = 5 };
        Assert.Equal(15, i.Available);
    }
}
