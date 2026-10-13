namespace Opdsy.Server.Host;

public static class OpdsyConfigurationSources
{
    public const string DefaultSecretsDirectory = "/run/secrets";
    public const string SecretsDirectoryKey = "Opdsy:SecretsDirectory";

    public static IConfigurationBuilder AddOpdsyOverrides(this IConfigurationBuilder builder, string secretsDirectory)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddEnvironmentVariables();
        builder.AddKeyPerFile(secretsDirectory, optional: true, reloadOnChange: false);
        return builder;
    }
}
