using Microsoft.Data.Sqlite;

namespace SecurityLab.Api;

public sealed record StoredDocument(Guid Id, string TenantId, string OwnerSubject, string Title);
public sealed record DocumentView(Guid Id, string Title);

public sealed class DocumentStore(string connectionString)
{
    public void Initialize()
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS documents (
                id TEXT NOT NULL PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                owner_sub TEXT NOT NULL,
                title TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_documents_scope
                ON documents (tenant_id, owner_sub);
            """;
        command.ExecuteNonQuery();
    }

    // The lab has no write API. This method is used to prepare synthetic test records.
    public void Insert(StoredDocument document)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO documents (id, tenant_id, owner_sub, title)
            VALUES ($id, $tenant, $subject, $title)
            """;
        command.Parameters.AddWithValue("$id", document.Id.ToString("D"));
        command.Parameters.AddWithValue("$tenant", document.TenantId);
        command.Parameters.AddWithValue("$subject", document.OwnerSubject);
        command.Parameters.AddWithValue("$title", document.Title);
        command.ExecuteNonQuery();
    }

    public DocumentView? FindVisible(Guid id, string tenantId, string subject)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, title FROM documents
            WHERE id = $id AND tenant_id = $tenant AND owner_sub = $subject
            LIMIT 1
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$subject", subject);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new DocumentView(Guid.Parse(reader.GetString(0)), reader.GetString(1))
            : null;
    }

    public IReadOnlyList<DocumentView> SearchVisible(string tenantId, string subject, string query)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, title FROM documents
            WHERE tenant_id = $tenant AND owner_sub = $subject
              AND title LIKE $pattern ESCAPE '\'
            ORDER BY title LIMIT 25
            """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$subject", subject);
        // Prevent %, _ and backslash in user input from acting as LIKE wildcards.
        var escaped = query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        command.Parameters.AddWithValue("$pattern", "%" + escaped + "%");
        var results = new List<DocumentView>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            results.Add(new DocumentView(Guid.Parse(reader.GetString(0)), reader.GetString(1)));
        return results;
    }
}
