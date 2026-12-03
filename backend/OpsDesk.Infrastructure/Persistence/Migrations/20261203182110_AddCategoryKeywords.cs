using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCategoryKeywords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "auto_category_id",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "auto_category_keyword",
                table: "tickets",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            // Lista vazia nas categorias que já existem: categoria sem palavra-chave não
            // classifica nada, que é como tudo funcionava antes.
            migrationBuilder.AddColumn<List<string>>(
                name: "keywords",
                table: "categories",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_auto_category_id",
                table: "tickets",
                column: "auto_category_id",
                filter: "auto_category_id IS NOT NULL");

            // As palavras-chave de partida para quem já tem o catálogo inicial — o seed só
            // cria categoria em banco vazio, e produção roda só --migrate. Pelo nome original,
            // e só no nome exato: categoria renomeada pelo administrador já é dele, e fica
            // sem palavra-chave até ele escrever as suas. Cópia das listas do DatabaseSeeder,
            // e não referência a elas: o que esta migration faz não pode mudar depois.
            foreach (var (name, keywords) in StarterKeywords)
            {
                var array = string.Join(", ", keywords.Select(k => $"'{k}'"));

                migrationBuilder.Sql(
                    $"UPDATE categories SET keywords = ARRAY[{array}]::text[] WHERE name = '{name}' AND keywords = '{{}}';");
            }
        }

        private static readonly (string Name, string[] Keywords)[] StarterKeywords =
        [
            ("Acesso", ["senha", "acesso", "login", "bloqueado", "bloqueada", "desbloquear", "permissao", "permissoes", "liberar acesso", "conta"]),
            ("Hardware", ["notebook", "computador", "monitor", "teclado", "mouse", "headset", "fone", "webcam", "carregador", "nao liga"]),
            ("Software", ["instalar", "instalacao", "licenca", "office", "excel", "word", "teams", "aplicativo"]),
            ("Rede", ["internet", "wifi", "wi-fi", "rede", "sem conexao", "cabo de rede", "ponto de rede"]),
            ("VPN", ["vpn", "forticlient", "acesso remoto", "remoto"]),
            ("E-mail", ["e-mail", "email", "outlook", "caixa de entrada", "caixa postal", "lista de distribuicao", "spam"]),
            ("Impressora", ["impressora*", "imprimir", "impressao", "toner", "scanner", "digitalizar", "papel"]),
            ("Banco de dados", ["banco de dados", "sql", "postgres*", "restaurar", "backup"]),
            ("Servidores", ["servidor*", "fora do ar"]),
            ("Cloud/Azure", ["azure", "nuvem", "cloud"])
        ];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_tickets_auto_category_id",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "auto_category_id",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "auto_category_keyword",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "keywords",
                table: "categories");
        }
    }
}
