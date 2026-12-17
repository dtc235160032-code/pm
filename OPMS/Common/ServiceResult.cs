namespace OPMS.Common;

/// <summary>Mã lỗi nghiệp vụ dùng chung (Bảng 3.10 - quy ước lỗi của OrderService).</summary>
public enum ErrorCode
{
    None = 0,
    Validation = 400,
    Forbidden = 403,
    NotFound = 404,
    OutOfStock = 409,
    InvalidState = 410,
    NotEligible = 422
}

/// <summary>Kết quả trả về của Service Layer: không ném exception cho lỗi nghiệp vụ.</summary>
public class ServiceResult
{
    public ErrorCode Error { get; init; } = ErrorCode.None;
    public string Message { get; init; } = "";
    public bool Ok => Error == ErrorCode.None;

    public static ServiceResult Success(string message = "") => new() { Message = message };
    public static ServiceResult Fail(ErrorCode code, string message) => new() { Error = code, Message = message };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Data { get; init; }

    public static ServiceResult<T> Success(T data, string message = "") =>
        new() { Data = data, Message = message };

    public new static ServiceResult<T> Fail(ErrorCode code, string message) =>
        new() { Error = code, Message = message };
}
