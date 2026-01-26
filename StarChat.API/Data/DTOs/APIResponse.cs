namespace StarChat.API.Data.DTOs
{
    public sealed class ApiResponse<T>
    {
        public int Status { get; init; }
        public string Message { get; init; } = string.Empty;
        public T? Data { get; init; }

        public static ApiResponse<T> Success(
            int status,
            string message,
            T? data = default)
        {
            return new ApiResponse<T>
            {
                Status = status,
                Message = message,
                Data = data
            };
        }

        public static ApiResponse<T> Fail(
            int status,
            string message,
            T? data = default)
        {
            return new ApiResponse<T>
            {
                Status = status,
                Message = message,
                Data = data
            };
        }
    }

}
