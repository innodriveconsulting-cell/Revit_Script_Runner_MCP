using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using ScriptRunner.Core.Security;

namespace ScriptRunner.Core.Tests;

public sealed class SessionFileWriterTests
{
    private static SessionInfo Sample(int pid) =>
        new(pid, @"\\.\pipe\RevitScriptRunner-" + pid, "secret-token", "2027", RunnerInfo.Version, 1, "Model A", DateTimeOffset.UtcNow);

    [Fact]
    public void WritesCamelCaseJsonAndDeletes()
    {
        using var temp = new TempFolder();
        var paths = new RunnerPaths(temp.Path);
        var writer = new SessionFileWriter(paths);

        string file = writer.Write(Sample(4242));
        using (JsonDocument json = JsonDocument.Parse(File.ReadAllText(file)))
        {
            Assert.Equal(4242, json.RootElement.GetProperty("pid").GetInt32());
            Assert.Equal("secret-token", json.RootElement.GetProperty("token").GetString());
            Assert.Equal(1, json.RootElement.GetProperty("protocolVersion").GetInt32());
            Assert.Equal("Model A", json.RootElement.GetProperty("documentTitle").GetString());
        }

        Assert.False(File.Exists(file + ".tmp"));
        writer.Delete(4242);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void FileAclGrantsOnlyTheCurrentUserWithoutInheritance()
    {
        using var temp = new TempFolder();
        string file = new SessionFileWriter(new RunnerPaths(temp.Path)).Write(Sample(7));

        FileSecurity security = new FileInfo(file).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);
        AuthorizationRuleCollection rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
        Assert.All(rules.Cast<FileSystemAccessRule>(), r => Assert.Equal(UserOnlyAcl.CurrentUser, r.IdentityReference));
        Assert.NotEmpty(rules);
    }

    [Fact]
    public void RewriteReplacesContent()
    {
        using var temp = new TempFolder();
        var writer = new SessionFileWriter(new RunnerPaths(temp.Path));
        writer.Write(Sample(9));
        string file = writer.Write(Sample(9) with { DocumentTitle = "Model B" });
        Assert.Contains("Model B", File.ReadAllText(file), StringComparison.Ordinal);
    }
}
