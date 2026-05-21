using DatabaseLib.Internal;
using NUnit.Framework;

namespace DatabaseLib.Tests.Unit;

[TestFixture]
public class CredentialRedactorTests
{
    [Test]
    public void Redact_Password_IsReplaced()
    {
        var result = CredentialRedactor.Redact("Host=localhost;Password=secret;Database=db;");
        Assert.That(result, Does.Contain("Password=***"));
        Assert.That(result, Does.Not.Contain("secret"));
    }

    [Test]
    public void Redact_Pwd_IsReplaced()
    {
        var result = CredentialRedactor.Redact("Server=s;Pwd=abc123;");
        Assert.That(result, Does.Contain("Pwd=***"));
        Assert.That(result, Does.Not.Contain("abc123"));
    }

    [Test]
    public void Redact_Username_IsReplaced()
    {
        var result = CredentialRedactor.Redact("Host=h;Username=admin;Password=x;");
        Assert.That(result, Does.Contain("Username=***"));
        Assert.That(result, Does.Not.Contain("admin"));
    }

    [Test]
    public void Redact_UserId_IsReplaced()
    {
        var result = CredentialRedactor.Redact("Server=s;User Id=sa;Password=p;");
        Assert.That(result, Does.Contain("User Id=***"));
        Assert.That(result, Does.Not.Contain("=sa"));
    }

    [Test]
    public void Redact_CaseInsensitive()
    {
        var result = CredentialRedactor.Redact("HOST=h;PASSWORD=MyPass;");
        Assert.That(result, Does.Contain("PASSWORD=***"));
        Assert.That(result, Does.Not.Contain("MyPass"));
    }

    [Test]
    public void Redact_NoCredentials_Unchanged()
    {
        var cs = "Host=localhost;Port=5432;Database=mydb;";
        Assert.That(CredentialRedactor.Redact(cs), Is.EqualTo(cs));
    }

    [Test]
    public void Redact_EmptyString_ReturnsEmpty()
    {
        Assert.That(CredentialRedactor.Redact(""), Is.EqualTo(""));
    }

    [Test]
    public void Redact_NullString_ReturnsEmpty()
    {
        Assert.That(CredentialRedactor.Redact(null!), Is.EqualTo(""));
    }

    [Test]
    public void Redact_MultipleCredentials_AllReplaced()
    {
        var result = CredentialRedactor.Redact("Host=h;Username=user;Password=pass;Database=db;");
        Assert.That(result, Does.Contain("Username=***"));
        Assert.That(result, Does.Contain("Password=***"));
        Assert.That(result, Does.Not.Contain("user;"));
        Assert.That(result, Does.Not.Contain("pass;"));
    }
}
