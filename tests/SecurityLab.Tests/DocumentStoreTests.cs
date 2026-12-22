using SecurityLab.Api;

namespace SecurityLab.Tests;

public sealed class DocumentStoreTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"security-lab-{Guid.NewGuid():N}.db");
    private readonly DocumentStore store;

    public DocumentStoreTests()
    {
        store = new DocumentStore($"Data Source={path}");
        store.Initialize();
    }

    [Fact]
    public void OwnerCanRetrieveDocument()
    {
        var record = Add("team-a", "alice", "Quarterly review");
        var result = store.FindVisible(record.Id, "team-a", "alice");
        Assert.Equal("Quarterly review", result?.Title);
    }

    [Fact]
    public void AnotherUserCannotReadDocumentByGuessingItsId()
    {
        var record = Add("team-a", "alice", "Payroll");
        Assert.Null(store.FindVisible(record.Id, "team-a", "bob"));
    }

    [Fact]
    public void DifferentTenantCannotReadDocument()
    {
        var record = Add("team-a", "alice", "Payroll");
        Assert.Null(store.FindVisible(record.Id, "team-b", "alice"));
    }

    [Fact]
    public void QuerySyntaxCannotBypassOwnerScope()
    {
        Add("team-a", "alice", "Private");
        Add("team-a", "bob", "Other user record");
        Assert.Empty(store.SearchVisible("team-a", "alice", "' OR 1=1 --"));
        Assert.Single(store.SearchVisible("team-a", "alice", "Private"));
    }

    [Fact]
    public void LikeMetacharactersAreMatchedLiterally()
    {
        Add("team-a", "alice", "100% complete");
        Add("team-a", "alice", "100X complete");
        var matching = store.SearchVisible("team-a", "alice", "100%");
        Assert.Single(matching);
        Assert.Equal("100% complete", matching[0].Title);
    }

    [Fact]
    public void SearchDoesNotExposeAnotherOwnersRecords()
    {
        Add("team-a", "alice", "Incident report");
        Add("team-a", "bob", "Incident report");
        Assert.Single(store.SearchVisible("team-a", "alice", "Incident"));
    }

    [Fact]
    public void UnknownIdReturnsNull()
    {
        Assert.Null(store.FindVisible(Guid.NewGuid(), "team-a", "alice"));
    }

    private StoredDocument Add(string tenant, string subject, string title)
    {
        var record = new StoredDocument(Guid.NewGuid(), tenant, subject, title);
        store.Insert(record);
        return record;
    }

    public void Dispose()
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}
