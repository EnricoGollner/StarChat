using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace StarChat.API.Controllers
{
    /// <summary>
    /// Faz a ação responder apenas com <see cref="StatusCode"/> (sem corpo) quando os dados recebidos são inválidos, no lugar do
    /// 400 automático do [ApiController]. Roda antes do filtro automático (ordem menor) e interrompe a execução da ação.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class InvalidModelStateStatusAttribute : ActionFilterAttribute
    {
        /// <summary>Status devolvido quando o ModelState é inválido.</summary>
        public int StatusCode { get; }

        /// <summary>Cria o filtro com o status a devolver para dados inválidos.</summary>
        public InvalidModelStateStatusAttribute(int statusCode)
        {
            StatusCode = statusCode;
            // O filtro automático do [ApiController] tem ordem -2000; este precisa rodar antes dele.
            Order = int.MinValue;
        }

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            if (!context.ModelState.IsValid)
                context.Result = new StatusCodeResult(StatusCode);
        }
    }
}
