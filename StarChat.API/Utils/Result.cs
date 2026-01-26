namespace StarChat.API.Utils
{
    public sealed class Result<T>
    {
        public bool Success { get; init; }
        public T? Data { get; init; }
        public IReadOnlyList<string> Errors { get; init; } = [];

        public static Result<T> Ok(T data) =>
            new()
            {
                Success = true,
                Data = data
            };

        public static Result<T> Ok() =>
            new()
            {
                Success = true
            };

        public static Result<T> Fail(IEnumerable<string> errors) =>
            new()
            {
                Success = false,
                Errors = errors.ToList()
            };

        public static Result<T> Fail(string error) =>
            Fail(new[] { error });
    }
}
