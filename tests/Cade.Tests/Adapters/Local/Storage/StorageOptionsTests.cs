using Cade.Adapters.Local.Storage;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Local.Storage;

public sealed class StorageOptionsTests
{
    [Fact]
    public void Set_path_must_be_absolute()
    {
        var validator = new StorageOptionsValidator();
        var relative = new StorageOptions { DataRoot = "data", SecretsFile = "secrets.env", PostgresEnvFile = "postgres.env" };
        var absolute = new StorageOptions { DataRoot = "/data", SecretsFile = "/secrets.env", PostgresEnvFile = "/postgres.env" };

        Assert.Equal(
            [
                "Cade:Storage:DataRoot must be an absolute path.",
                "Cade:Storage:SecretsFile must be an absolute path.",
                "Cade:Storage:PostgresEnvFile must be an absolute path.",
            ],
            validator.Validate(Options.DefaultName, relative).Failures);
        Assert.True(validator.Validate(Options.DefaultName, absolute).Succeeded);
        Assert.True(validator.Validate(Options.DefaultName, new StorageOptions()).Succeeded);
    }
}
