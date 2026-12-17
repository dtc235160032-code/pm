using System.Text.Json;

namespace OPMS.Common;

/// <summary>Giỏ hàng lưu trong Session (MedicineId -> số lượng) + khóa chống đặt trùng (Idempotency key).</summary>
public class CartState
{
    private const string SessionKey = "opms.cart";

    public Dictionary<int, int> Items { get; set; } = new();
    public string CheckoutKey { get; set; } = Guid.NewGuid().ToString("N");

    public static CartState Load(ISession session)
    {
        var json = session.GetString(SessionKey);
        if (string.IsNullOrEmpty(json)) return new CartState();
        try { return JsonSerializer.Deserialize<CartState>(json) ?? new CartState(); }
        catch (JsonException) { return new CartState(); }
    }

    public void Save(ISession session) => session.SetString(SessionKey, JsonSerializer.Serialize(this));

    /// <summary>Giỏ thay đổi thì sinh key mới; giỏ không đổi (F5, bấm đúp) thì giữ nguyên key.</summary>
    public void Touch() => CheckoutKey = Guid.NewGuid().ToString("N");

    public static void Clear(ISession session) => session.Remove(SessionKey);
}
