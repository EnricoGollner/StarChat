namespace StarChat.Core.Data.DTOs
{
    public class APIResponse<T>
    {
        public string Message { get; set; } = string.Empty;
        public T? Data { get; set; }

        public static APIResponse<T> Success(T data, string message = "Sucesso") 
            => new() { Message = message, Data = data };

        public static APIResponse<T> Fail(string message, T? data = default)
            => new() { Message = message, Data = data };
    }
}
