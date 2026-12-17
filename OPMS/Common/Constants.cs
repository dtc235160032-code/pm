namespace OPMS.Common;

public static class Roles
{
    public const string Customer = "Customer";
    public const string Pharmacist = "Pharmacist";
    public const string Staff = "Staff";        // Nhân viên kho & điều phối
    public const string Shipper = "Shipper";    // Nhân viên giao nhận
    public const string Admin = "Admin";

    public static readonly string[] All = { Customer, Pharmacist, Staff, Shipper, Admin };
}

public static class OrderStatus
{
    public const string PendingReview = "PendingReview";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
    public const string Shipping = "Shipping";
    public const string Delivered = "Delivered";
    public const string Failed = "Failed";
}

public static class ReservationStatus
{
    public const string Active = "Active";
    public const string Released = "Released";
    public const string Consumed = "Consumed";
}

public static class InvoiceState
{
    public const string Unpaid = "Unpaid";
    public const string Paid = "Paid";
    public const string Void = "Void";
}

public static class ShipmentState
{
    public const string Assigned = "Assigned";
    public const string PickedUp = "PickedUp";
    public const string Delivered = "Delivered";
    public const string Failed = "Failed";
}
