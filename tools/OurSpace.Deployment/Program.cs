using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Bff.Infrastructure;
using OurSpace.Deployment;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;
using OurSpace.Profiles.Infrastructure;

if (args.Length == 0) throw new ArgumentException("Use initialize or migrate.");
if (args[0] == "initialize")
{
    var directory = Path.GetFullPath(".local/deployment");
    Directory.CreateDirectory(directory);
    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    var marker = Path.Combine(directory, "initialized");
    if (File.Exists(marker))
    {
        Upgrade(directory);
        Console.WriteLine("Local deployment secrets already initialized; additive upgrades applied.");
        return;
    }
    if (Directory.EnumerateFiles(directory).Any()) throw new InvalidOperationException("Incomplete initialization: inspect .local/deployment before retrying.");
    var password = Secret();
    using var caKey = RSA.Create(3072);
    var caRequest = new CertificateRequest("CN=OurSpace local deployment CA", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    caRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
    caRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
    using var ca = caRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(2));
    File.WriteAllText(Path.Combine(directory, "ca.crt"), ca.ExportCertificatePem());
    File.WriteAllBytes(Path.Combine(directory, "ca.pfx"), ca.Export(X509ContentType.Pfx, password));
    IssueTls(directory, ca);
    foreach (var name in new[] { "signing", "encryption", "identity-protection", "bff-protection" })
    {
        using var key = RSA.Create(3072);
        var request = new CertificateRequest("CN=OurSpace local " + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllBytes(Path.Combine(directory, name + ".pfx"), certificate.Export(X509ContentType.Pfx, password));
    }
    var clientSecret = Secret();
    var migrations = new Dictionary<string, object>(StringComparer.Ordinal);
    foreach (var name in new[] { "profiles", "identity", "bff" })
    {
        var ownerPassword = Secret();
        var runtimePassword = Secret();
        var owner = "ourspace_" + name;
        var runtime = owner + "_app";
        File.WriteAllText(Path.Combine(directory, name + "-db-password"), ownerPassword);
        migrations[name] = new { OwnerConnection = Connection(name, owner, ownerPassword), RuntimeRole = runtime, RuntimePassword = runtimePassword };
        var settings = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["ConnectionStrings"] = new Dictionary<string, string>(StringComparer.Ordinal) { [name == "bff" ? "Bff" : char.ToUpperInvariant(name[0]) + name[1..]] = Connection(name, runtime, runtimePassword) },
            ["AllowedHosts"] = name + ".localhost;localhost",
            ["Logging"] = new { LogLevel = new Dictionary<string, string>(StringComparer.Ordinal) { ["Default"] = "Warning", ["Microsoft.Hosting.Lifetime"] = "Information" } },
            ["Proxy"] = new { KnownProxies = new[] { "172.29.249.10" }, AllowedHosts = new[] { name + ".localhost" } },
        };
        if (name != "profiles")
            settings["DataProtection"] = new { KeyPath = "/var/ourspace/keys", Certificate = "/run/secrets/" + name + "-protection.pfx", CertificatePassword = password };
        if (name == "identity")
        {
            settings["Identity"] = new
            {
                Issuer = "https://identity.localhost:7443",
                BffOrigin = "https://app.localhost:7443",
                ClientSecret = clientSecret,
                SigningCertificate = "/run/secrets/signing.pfx",
                SigningCertificatePassword = password,
                EncryptionCertificate = "/run/secrets/encryption.pfx",
                EncryptionCertificatePassword = password
            };
            settings["Email"] = new { Host = "mailpit", Port = 1025, From = "accounts@ourspace.test", UseTls = true, CheckCertificateRevocation = false };
        }
        else if (name == "bff")
        {
            settings["AllowedHosts"] = "app.localhost;localhost";
            settings["Proxy"] = new { KnownProxies = new[] { "172.29.249.10" }, AllowedHosts = new[] { "app.localhost" } };
            settings["Bff"] = new { Authority = "https://identity.localhost:7443", ClientSecret = clientSecret, ProfilesOrigin = "https://profiles.localhost:7443" };
        }
        else settings["Authentication"] = new { Authority = "https://identity.localhost:7443", Audience = "ourspace.profiles" };
        WriteJson(Path.Combine(directory, name + ".json"), settings);
    }
    WriteJson(Path.Combine(directory, "migrations.json"), migrations);
    Upgrade(directory);
    File.WriteAllText(Path.Combine(directory, "initialized"), "Local-only credentials. Do not commit or distribute.\n");
    Console.WriteLine("Local deployment credentials and certificates initialized under ignored .local/deployment.");
}
else if (args[0] == "migrate")
{
    using var settings = JsonDocument.Parse(File.ReadAllText("/run/secrets/migrations.json"));
    foreach (var item in settings.RootElement.EnumerateObject())
    {
        var connection = item.Value.GetProperty("OwnerConnection").GetString()!;
        if (item.Name == "identity")
        {
            await using var database = new IdentityStoreContext(new DbContextOptionsBuilder<IdentityStoreContext>().UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        else if (item.Name == "bff")
        {
            await using var database = new SessionDbContext(new DbContextOptionsBuilder<SessionDbContext>().UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        else
        {
            await using var database = new ProfilesDbContext(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        var role = item.Value.GetProperty("RuntimeRole").GetString()!;
        var password = item.Value.GetProperty("RuntimePassword").GetString()!;
        if (!System.Text.RegularExpressions.Regex.IsMatch(role, "^ourspace_(identity|profiles|bff)_app$") ||
            !System.Text.RegularExpressions.Regex.IsMatch(password, "^[A-F0-9]{64}$")) throw new InvalidOperationException("Unexpected runtime-role credentials.");
        await using var admin = new NpgsqlConnection(connection);
        await admin.OpenAsync();
        await using var command = new NpgsqlCommand($"""
            DO $$ BEGIN
                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{role}') THEN CREATE ROLE "{role}" LOGIN; END IF;
            END $$;
            ALTER ROLE "{role}" PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION;
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
            GRANT CONNECT ON DATABASE "ourspace_{item.Name}" TO "{role}";
            GRANT USAGE ON SCHEMA public TO "{role}";
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO "{role}";
            REVOKE INSERT, UPDATE, DELETE ON TABLE "__EFMigrationsHistory" FROM "{role}";
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO "{role}";
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO "{role}";
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO "{role}";
            """, admin);
        await command.ExecuteNonQueryAsync();
        Console.WriteLine(item.Name + " migrations and runtime-role grants complete.");
    }

    await ProvisionBrokerAsync();
}
else throw new ArgumentException("Unknown deployment command.");

static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

// Additive, idempotent upgrades for existing local deployments. Existing passwords, keys and secrets are never
// regenerated; only missing settings are added and the TLS certificate is reissued (same CA) when a name is missing.
static void Upgrade(string directory)
{
    const string contentOrigin = "https://content.localhost:7443";
    const string identityOrigin = "https://identity.localhost:7443";
    var workerSecret = GetOrCreateSecret(directory, "worker-client-secret");
    var profilesServiceSecret = GetOrCreateSecret(directory, "profiles-service-client-secret");
    var bffServiceSecret = GetOrCreateSecret(directory, "bff-service-client-secret");
    var rabbitAdminSecret = GetOrCreateSecret(directory, "rabbitmq-admin-password");
    var rabbitIdentitySecret = GetOrCreateSecret(directory, "rabbitmq-identity-password");
    var rabbitProfilesSecret = GetOrCreateSecret(directory, "rabbitmq-profiles-password");
    var rabbitBffSecret = GetOrCreateSecret(directory, "rabbitmq-bff-password");
    var rabbitConfig = string.Join('\n',
    [
        "listeners.tcp = none",
        "listeners.ssl.default = 5671",
        "ssl_options.cacertfile = /run/secrets/ca.crt",
        "ssl_options.certfile = /run/secrets/tls.crt",
        "ssl_options.keyfile = /run/secrets/tls.key",
        "ssl_options.verify = verify_none",
        "ssl_options.fail_if_no_peer_cert = false",
        "management.tcp.ip = 0.0.0.0",
        "management.tcp.port = 15672",
        "default_user = ourspace_admin",
        "default_pass = " + rabbitAdminSecret,
    ]) + "\n";
    File.WriteAllText(Path.Combine(directory, "rabbitmq.conf"), rabbitConfig);
    WriteJson(Path.Combine(directory, "broker-admin.json"), new
    {
        Host = "rabbitmq",
        Port = 5671,
        VirtualHost = "/",
        Username = "ourspace_admin",
        Password = rabbitAdminSecret,
        Tls = true,
        CaCertificatePath = "/run/secrets/ca.crt",
        Exchange = AccountLifecycleProtocol.Exchange,
        RoutingKey = AccountLifecycleProtocol.RoutingKey,
        ProfilesQueue = AccountLifecycleProtocol.ProfilesQueue,
        BffQueue = AccountLifecycleProtocol.BffQueue,
        IdentityPublisher = new { Username = "ourspace_identity_pub", Password = rabbitIdentitySecret },
        ProfilesConsumer = new { Username = "ourspace_profiles_consumer", Password = rabbitProfilesSecret },
        BffConsumer = new { Username = "ourspace_bff_consumer", Password = rabbitBffSecret },
    });

    // AI generation is disabled until the operator adds a provider key and selects a provider in llm.env.
    var llmKeyPath = Path.Combine(directory, "llm-api-key");
    if (!File.Exists(llmKeyPath)) File.WriteAllText(llmKeyPath, string.Empty);
    var llmEnvPath = Path.Combine(directory, "llm.env");
    if (!File.Exists(llmEnvPath))
    {
        File.WriteAllText(llmEnvPath, """
            # AI generation provider for the generator service. Put the API key alone in llm-api-key (same folder).
            # Then run: docker compose -f infra/compose.yml up -d generator
            LLM_PROVIDER=none

            # Anthropic (default model claude-opus-5-5):
            # LLM_PROVIDER=anthropic
            # LLM_API_KEY_FILE=/run/secrets/llm-api-key
            # LLM_MODEL=claude-opus-5-5
            # LLM_EFFORT=medium

            # OpenCode Go with DeepSeek V4.1 Flash (the key is a Go personal API key):
            # LLM_PROVIDER=openai-compatible
            # LLM_API_KEY_FILE=/run/secrets/llm-api-key
            # LLM_BASE_URL=https://opencode.ai/inference/go/openai/v1
            # LLM_MODEL=deepseek-v4.1-flash
            # LLM_STRUCTURED_OUTPUT=json_object
            # GENERATION_TARGET=document

            # Any OpenAI-compatible API (OpenAI, OpenRouter, Mistral, Groq, a local Ollama or vLLM server):
            # LLM_PROVIDER=openai-compatible
            # LLM_API_KEY_FILE=/run/secrets/llm-api-key
            # LLM_BASE_URL=https://api.openai.com/v1
            # LLM_MODEL=<model id>
            # LLM_STRUCTURED_OUTPUT=json_schema
            # LLM_MAX_TOKENS_PARAM=max_completion_tokens
            # LLM_JSON_STRICT=off for schemas with optional fields (document target)

            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    var identityPath = Path.Combine(directory, "identity.json");
    var identity = JsonNode.Parse(File.ReadAllText(identityPath))!.AsObject();
    identity["Identity"]!["WorkerClientSecret"] = workerSecret;
    identity["Identity"]!["ProfilesServiceClientSecret"] = profilesServiceSecret;
    identity["Identity"]!["BffServiceClientSecret"] = bffServiceSecret;
    identity["Broker"] = BrokerSettingsNode("ourspace_identity_pub", rabbitIdentitySecret);
    if (identity["Admin"] is null)
    {
        // Accounts that may decide appealed moderation reviews. Empty by default.
        identity["Admin"] = new JsonObject { ["UserIds"] = new JsonArray() };
    }

    WriteNode(identityPath, identity);

    var profilesPath = Path.Combine(directory, "profiles.json");
    var profiles = JsonNode.Parse(File.ReadAllText(profilesPath))!.AsObject();
    profiles["AllowedHosts"] = "profiles.localhost;content.localhost;localhost";
    profiles["Proxy"]!["AllowedHosts"] = new JsonArray("profiles.localhost", "content.localhost");
    profiles["Authentication"]!["WorkerClientId"] = "ourspace-worker";
    profiles["Eligibility"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["ClientId"] = ServiceAuthentication.ProfilesClientId,
        ["ClientSecret"] = profilesServiceSecret,
    };
    profiles["Preview"] = new JsonObject { ["ContentOrigin"] = contentOrigin };
    profiles["Broker"] = BrokerSettingsNode("ourspace_profiles_consumer", rabbitProfilesSecret);
    WriteNode(profilesPath, profiles);

    var bffPath = Path.Combine(directory, "bff.json");
    var bff = JsonNode.Parse(File.ReadAllText(bffPath))!.AsObject();
    bff["Bff"]!["ContentOrigin"] = contentOrigin;
    bff["Eligibility"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["ClientId"] = ServiceAuthentication.BffClientId,
        ["ClientSecret"] = bffServiceSecret,
    };
    bff["Broker"] = BrokerSettingsNode("ourspace_bff_consumer", rabbitBffSecret);
    WriteNode(bffPath, bff);

    var tlsPath = Path.Combine(directory, "tls.crt");
    using var current = X509Certificate2.CreateFromPem(File.ReadAllText(tlsPath));
    if (!current.MatchesHostname("content.localhost") || !current.MatchesHostname("rabbitmq"))
    {
        var password = identity["Identity"]!["SigningCertificatePassword"]!.GetValue<string>();
        using var ca = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(directory, "ca.pfx"), password, X509KeyStorageFlags.Exportable);
        IssueTls(directory, ca);
        Console.WriteLine("TLS certificate reissued by the existing local CA to add content.localhost and rabbitmq.");
    }
}

static JsonObject BrokerSettingsNode(string username, string password) => new()
{
    ["Host"] = "rabbitmq",
    ["Port"] = 5671,
    ["VirtualHost"] = "/",
    ["Username"] = username,
    ["Password"] = password,
    ["Tls"] = true,
    ["CaCertificatePath"] = "/run/secrets/ca.crt",
    ["Exchange"] = AccountLifecycleProtocol.Exchange,
    ["RoutingKey"] = AccountLifecycleProtocol.RoutingKey,
    ["ProfilesQueue"] = AccountLifecycleProtocol.ProfilesQueue,
    ["BffQueue"] = AccountLifecycleProtocol.BffQueue,
    ["MaxRetries"] = 5,
    ["RetryDelayMilliseconds"] = 1000,
    ["PrefetchCount"] = 10,
};

static async Task ProvisionBrokerAsync()
{
    const string path = "/run/secrets/broker-admin.json";
    if (!File.Exists(path)) return;
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var admin = JsonSerializer.Deserialize<BrokerAdminSettings>(File.ReadAllText(path), options)
        ?? throw new InvalidOperationException("broker-admin.json is empty.");
    var broker = new BrokerSettings
    {
        Host = admin.Host,
        Port = admin.Port,
        VirtualHost = admin.VirtualHost,
        Username = admin.Username,
        Password = admin.Password,
        Tls = admin.Tls,
        CaCertificatePath = admin.CaCertificatePath,
        Exchange = admin.Exchange,
        RoutingKey = admin.RoutingKey,
        ProfilesQueue = admin.ProfilesQueue,
        BffQueue = admin.BffQueue,
    };
    using var http = new HttpClient { BaseAddress = new Uri($"http://{admin.Host}:15672"), Timeout = TimeSpan.FromSeconds(10) };
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
        Convert.ToBase64String(Encoding.UTF8.GetBytes(admin.Username + ":" + admin.Password)));
    var ready = false;
    for (var attempt = 0; attempt < 60; attempt++)
    {
        try
        {
            using var overview = await http.GetAsync("/api/overview");
            if (overview.IsSuccessStatusCode)
            {
                ready = true;
                break;
            }
        }
        catch (HttpRequestException)
        {
        }
        catch (TaskCanceledException)
        {
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
    }

    if (!ready) throw new InvalidOperationException("RabbitMQ management API did not become ready.");
    await ProvisionBrokerUserAsync(http, admin.VirtualHost, admin.IdentityPublisher,
        configure: "^$",
        write: "^" + Regex.Escape(admin.Exchange) + "$",
        read: "^$");
    await ProvisionConsumerAsync(http, admin.VirtualHost, admin.ProfilesConsumer, admin.ProfilesQueue);
    await ProvisionConsumerAsync(http, admin.VirtualHost, admin.BffConsumer, admin.BffQueue);

    await using var connection = await RabbitMqConnections.ConnectAsync(broker, "ourspace-deployment", CancellationToken.None);
    await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken.None);
    await RabbitMqTopology.ProvisionAccountLifecycleAsync(channel, broker, CancellationToken.None);
    Console.WriteLine("RabbitMQ users, permissions and account-lifecycle topology provisioned.");
}

static async Task ProvisionConsumerAsync(HttpClient http, string virtualHost, BrokerUser user, string queue)
{
    var ownResources = "^(?:" + Regex.Escape(queue) + "|" + Regex.Escape(queue + AccountLifecycleProtocol.RetrySuffix) + "|" +
        Regex.Escape(queue + AccountLifecycleProtocol.DeadLetterSuffix) + ")$";
    await ProvisionBrokerUserAsync(http, virtualHost, user, configure: "^$", write: ownResources, read: ownResources);
}

static async Task ProvisionBrokerUserAsync(
    HttpClient http, string virtualHost, BrokerUser user, string configure, string write, string read)
{
    using var createUser = await http.PutAsJsonAsync("/api/users/" + Uri.EscapeDataString(user.Username),
        new { password = user.Password, tags = string.Empty });
    createUser.EnsureSuccessStatusCode();
    using var permissions = await http.PutAsJsonAsync(
        "/api/permissions/" + Uri.EscapeDataString(virtualHost) + "/" + Uri.EscapeDataString(user.Username),
        new { configure, write, read });
    permissions.EnsureSuccessStatusCode();
}

static string GetOrCreateSecret(string directory, string name)
{
    var path = Path.Combine(directory, name);
    if (!File.Exists(path)) File.WriteAllText(path, Secret());
    return File.ReadAllText(path).Trim();
}

static void IssueTls(string directory, X509Certificate2 ca)
{
    using var tlsKey = RSA.Create(3072);
    var tlsRequest = new CertificateRequest("CN=app.localhost", tlsKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var names = new SubjectAlternativeNameBuilder();
    foreach (var name in new[] { "app.localhost", "identity.localhost", "profiles.localhost", "content.localhost", "rabbitmq", "mailpit", "localhost" }) names.AddDnsName(name);
    tlsRequest.CertificateExtensions.Add(names.Build());
    tlsRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
    tlsRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
    tlsRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
    using var issued = tlsRequest.Create(ca, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1), RandomNumberGenerator.GetBytes(16));
    File.WriteAllText(Path.Combine(directory, "tls.crt"), issued.ExportCertificatePem() + "\n" + ca.ExportCertificatePem());
    File.WriteAllText(Path.Combine(directory, "tls.key"), tlsKey.ExportPkcs8PrivateKeyPem());
}

static void WriteNode(string path, JsonNode node) =>
    File.WriteAllText(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
static string Connection(string service, string username, string password) =>
    new NpgsqlConnectionStringBuilder { Host = service + "-db", Database = "ourspace_" + service, Username = username, Password = password }.ConnectionString;
static void WriteJson(string file, object value) => File.WriteAllText(file, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }) + "\n");

namespace OurSpace.Deployment
{
    public sealed class BrokerAdminSettings
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; }
        public string VirtualHost { get; set; } = "/";
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool Tls { get; set; } = true;
        public string CaCertificatePath { get; set; } = string.Empty;
        public string Exchange { get; set; } = AccountLifecycleProtocol.Exchange;
        public string RoutingKey { get; set; } = AccountLifecycleProtocol.RoutingKey;
        public string ProfilesQueue { get; set; } = AccountLifecycleProtocol.ProfilesQueue;
        public string BffQueue { get; set; } = AccountLifecycleProtocol.BffQueue;
        public BrokerUser IdentityPublisher { get; set; } = new();
        public BrokerUser ProfilesConsumer { get; set; } = new();
        public BrokerUser BffConsumer { get; set; } = new();
    }

    public sealed class BrokerUser
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}
