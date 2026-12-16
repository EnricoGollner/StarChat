using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarChat.API.Data.Migrations
{
    /// <summary>Cria a extensão <c>unaccent</c> e a função imutável <c>starchat_unaccent</c> usada pela busca sem acentos.</summary>
    /// <remarks>
    /// <c>unaccent</c> é só <c>stable</c>; a função própria fixa o dicionário e o esquema, o que permite marcá-la como
    /// <c>immutable</c> e usá-la em índices no futuro.
    /// </remarks>
    public partial class AddUnaccentSearchFunction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent SCHEMA public;");
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION public.starchat_unaccent(text) RETURNS text
                LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
                AS $$ SELECT public.unaccent('public.unaccent'::regdictionary, $1) $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A extensão fica: pode estar em uso por outros objetos do banco.
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.starchat_unaccent(text);");
        }
    }
}
