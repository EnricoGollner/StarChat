using static System.Runtime.InteropServices.JavaScript.JSType;

namespace StarChat.Blazor.Data
{
    public sealed class Result
    {
        public bool Success { get; init; }
        public IReadOnlyList<string> Errors { get; init; } = [];

        public static Result Ok() => new() { Success = true };
        public static Result Fail(IEnumerable<string> errors) =>
            new() {
                Success = false,
                Errors = [.. errors]
            };

        public static Result Fail(string error) => Fail([error]);
    }

    public sealed class Result<T>
    {
        public bool Success { get; init; }
        public T? Data { get; set; }
        public IReadOnlyList<string> Errors { get; init; } = [];

        public static Result<T> Ok(T? data) => new() { Success = true, Data = data };
        public static Result<T> Fail(IEnumerable<string> errors) =>
            new() { Success = false, Errors = [.. errors] };

        public static Result<T> Fail(string error) =>
            Fail([error]);
    }
}
