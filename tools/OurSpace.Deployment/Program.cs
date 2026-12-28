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
using OurSpace.Content.Application;
using OurSpace.Content.Infrastructure;
using OurSpace.Deployment;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;
using OurSpace.Profiles.Infrastructure;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;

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
    foreach (var name in new[] { "profiles", "identity", "bff", "social-graph", "content" })
    {
        var ownerPassword = Secret();
        var runtimePassword = Secret();
        var databaseSuffix = name == "social-graph" ? "social_graph" : name;
        var owner = "ourspace_" + databaseSuffix;
        var runtime = owner + "_app";
        var database = "ourspace_" + databaseSuffix;
        File.WriteAllText(Path.Combine(directory, name + "-db-password"), ownerPassword);
        migrations[name] = new
        {
            OwnerConnection = Connection(name, database, owner, ownerPassword),
            Database = database,
            RuntimeRole = runtime,
            RuntimePassword = runtimePassword,
        };
        var settings = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["ConnectionStrings"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [name switch { "bff" => "Bff", "social-graph" => "SocialGraph", _ => char.ToUpperInvariant(name[0]) + name[1..] }] =
                    Connection(name, database, runtime, runtimePassword),
            },
            ["AllowedHosts"] = name + ".localhost;localhost",
            ["Logging"] = new { LogLevel = new Dictionary<string, string>(StringComparer.Ordinal) { ["Default"] = "Warning", ["Microsoft.Hosting.Lifetime"] = "Information" } },
            ["Proxy"] = new { KnownProxies = new[] { "172.29.249.10" }, AllowedHosts = new[] { name + ".localhost" } },
        };
        if (name is not ("profiles" or "social-graph" or "content"))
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
            settings["Bff"] = new
            {
                Authority = "https://identity.localhost:7443",
                ClientSecret = clientSecret,
                ProfilesOrigin = "https://profiles.localhost:7443",
                SocialGraphOrigin = "https://social-graph.localhost:7443",
                ContentServiceOrigin = "https://content-api.localhost:7443",
            };
        }
        else if (name == "profiles") settings["Authentication"] = new { Authority = "https://identity.localhost:7443", Audience = "ourspace.profiles" };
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
        var databaseName = item.Name switch
        {
            "social-graph" => "ourspace_social_graph",
            _ => "ourspace_" + item.Name,
        };
        if (item.Value.TryGetProperty("Database", out var configuredDatabase) &&
            configuredDatabase.GetString() != databaseName)
            throw new InvalidOperationException("Unexpected database name for " + item.Name + ".");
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
        else if (item.Name == "social-graph")
        {
            await using var database = new SocialGraphDbContext(new DbContextOptionsBuilder<SocialGraphDbContext>().UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        else if (item.Name == "content")
        {
            await using var database = new ContentDbContext(new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        else
        {
            await using var database = new ProfilesDbContext(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        var role = item.Value.GetProperty("RuntimeRole").GetString()!;
        var password = item.Value.GetProperty("RuntimePassword").GetString()!;
        if (!System.Text.RegularExpressions.Regex.IsMatch(role, @"^ourspace_(identity|profiles|bff|social_graph|content)_app$") ||
            !System.Text.RegularExpressions.Regex.IsMatch(password, "^[A-F0-9]{64}$")) throw new InvalidOperationException("Unexpected runtime-role credentials.");
        await using var admin = new NpgsqlConnection(connection);
        await admin.OpenAsync();
        await using var command = new NpgsqlCommand($"""
            DO $$ BEGIN
                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{role}') THEN CREATE ROLE "{role}" LOGIN; END IF;
            END $$;
            ALTER ROLE "{role}" PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION;
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
            GRANT CONNECT ON DATABASE "{databaseName}" TO "{role}";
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
    var socialGraphServiceSecret = GetOrCreateSecret(directory, "social-graph-service-client-secret");
    var contentServiceSecret = GetOrCreateSecret(directory, "content-service-client-secret");
    var rabbitAdminSecret = GetOrCreateSecret(directory, "rabbitmq-admin-password");
    var rabbitIdentitySecret = GetOrCreateSecret(directory, "rabbitmq-identity-password");
    var rabbitProfilesSecret = GetOrCreateSecret(directory, "rabbitmq-profiles-password");
    var rabbitBffSecret = GetOrCreateSecret(directory, "rabbitmq-bff-password");
    var rabbitSocialGraphSecret = GetOrCreateSecret(directory, "rabbitmq-social-graph-password");
    var rabbitContentSecret = GetOrCreateSecret(directory, "rabbitmq-content-password");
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
        SocialGraphExchange = SocialGraphEventTypes.Exchange,
        SocialGraphPublisher = new { Username = "ourspace_social_graph_pub", Password = rabbitSocialGraphSecret },
        ContentExchange = ContentEventTypes.Exchange,
        ContentPublisher = new { Username = "ourspace_content_pub", Password = rabbitContentSecret },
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
    identity["Identity"]!["SocialGraphServiceClientSecret"] = socialGraphServiceSecret;
    identity["Identity"]!["ContentServiceClientSecret"] = contentServiceSecret;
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
    bff["Bff"]!["SocialGraphOrigin"] = "https://social-graph.localhost:7443";
    bff["Bff"]!["ContentServiceOrigin"] = "https://content-api.localhost:7443";
    bff["Eligibility"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["ClientId"] = ServiceAuthentication.BffClientId,
        ["ClientSecret"] = bffServiceSecret,
    };
    bff["Broker"] = BrokerSettingsNode("ourspace_bff_consumer", rabbitBffSecret);
    WriteNode(bffPath, bff);

    var migrationsPath = Path.Combine(directory, "migrations.json");
    var migrations = JsonNode.Parse(File.ReadAllText(migrationsPath))!.AsObject();
    if (migrations["social-graph"] is null)
    {
        var ownerPassword = GetOrCreateSecret(directory, "social-graph-db-password");
        migrations["social-graph"] = new JsonObject
        {
            ["OwnerConnection"] = Connection(
                "social-graph", "ourspace_social_graph", "ourspace_social_graph", ownerPassword),
            ["Database"] = "ourspace_social_graph",
            ["RuntimeRole"] = "ourspace_social_graph_app",
            ["RuntimePassword"] = Secret(),
        };
        WriteNode(migrationsPath, migrations);
    }

    if (migrations["content"] is null)
    {
        var ownerPassword = GetOrCreateSecret(directory, "content-db-password");
        migrations["content"] = new JsonObject
        {
            ["OwnerConnection"] = Connection(
                "content", "ourspace_content", "ourspace_content", ownerPassword),
            ["Database"] = "ourspace_content",
            ["RuntimeRole"] = "ourspace_content_app",
            ["RuntimePassword"] = Secret(),
        };
        WriteNode(migrationsPath, migrations);
    }

    var socialGraphPath = Path.Combine(directory, "social-graph.json");
    if (!File.Exists(socialGraphPath))
    {
        WriteJson(socialGraphPath, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["ConnectionStrings"] = new Dictionary<string, string>(StringComparer.Ordinal) { ["SocialGraph"] = string.Empty },
            ["AllowedHosts"] = "social-graph.localhost;localhost",
            ["Logging"] = new { LogLevel = new Dictionary<string, string>(StringComparer.Ordinal) { ["Default"] = "Warning", ["Microsoft.Hosting.Lifetime"] = "Information" } },
            ["Proxy"] = new JsonObject
            {
                ["KnownProxies"] = new JsonArray("172.29.249.10"),
                ["AllowedHosts"] = new JsonArray("social-graph.localhost"),
            },
        });
    }

    var socialGraphRuntimePassword = migrations["social-graph"]!["RuntimePassword"]!.GetValue<string>();
    var socialGraph = JsonNode.Parse(File.ReadAllText(socialGraphPath))!.AsObject();
    socialGraph["ConnectionStrings"]!["SocialGraph"] = Connection(
        "social-graph", "ourspace_social_graph", "ourspace_social_graph_app", socialGraphRuntimePassword);
    socialGraph["AllowedHosts"] = "social-graph.localhost;localhost";
    socialGraph["Proxy"] = new JsonObject
    {
        ["KnownProxies"] = new JsonArray("172.29.249.10"),
        ["AllowedHosts"] = new JsonArray("social-graph.localhost"),
    };
    socialGraph["Authentication"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["Audience"] = ServiceAuthentication.SocialGraphScope,
    };
    socialGraph["Eligibility"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["ClientId"] = ServiceAuthentication.SocialGraphServiceClientId,
        ["ClientSecret"] = socialGraphServiceSecret,
    };
    socialGraph["Broker"] = new JsonObject
    {
        ["Host"] = "rabbitmq",
        ["Port"] = 5671,
        ["VirtualHost"] = "/",
        ["Username"] = "ourspace_social_graph_pub",
        ["Password"] = rabbitSocialGraphSecret,
        ["Tls"] = true,
        ["CaCertificatePath"] = "/run/secrets/ca.crt",
        ["Exchange"] = SocialGraphEventTypes.Exchange,
    };
    WriteNode(socialGraphPath, socialGraph);

    var contentPath = Path.Combine(directory, "content.json");
    if (!File.Exists(contentPath))
    {
        WriteJson(contentPath, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["ConnectionStrings"] = new Dictionary<string, string>(StringComparer.Ordinal) { ["Content"] = string.Empty },
            ["AllowedHosts"] = "content-api.localhost;content.localhost;localhost",
            ["Logging"] = new { LogLevel = new Dictionary<string, string>(StringComparer.Ordinal) { ["Default"] = "Warning", ["Microsoft.Hosting.Lifetime"] = "Information" } },
            ["Proxy"] = new JsonObject
            {
                ["KnownProxies"] = new JsonArray("172.29.249.10"),
                ["AllowedHosts"] = new JsonArray("content-api.localhost", "content.localhost"),
            },
        });
    }

    var contentRuntimePassword = migrations["content"]!["RuntimePassword"]!.GetValue<string>();
    var content = JsonNode.Parse(File.ReadAllText(contentPath))!.AsObject();
    content["ConnectionStrings"]!["Content"] = Connection(
        "content", "ourspace_content", "ourspace_content_app", contentRuntimePassword);
    content["AllowedHosts"] = "content-api.localhost;content.localhost;localhost";
    content["Proxy"] = new JsonObject
    {
        ["KnownProxies"] = new JsonArray("172.29.249.10"),
        ["AllowedHosts"] = new JsonArray("content-api.localhost", "content.localhost"),
    };
    content["Authentication"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["Audience"] = ServiceAuthentication.ContentScope,
    };
    content["Eligibility"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["ClientId"] = ServiceAuthentication.ContentServiceClientId,
        ["ClientSecret"] = contentServiceSecret,
    };
    content["SocialGraph"] = new JsonObject
    {
        ["Authority"] = identityOrigin,
        ["Origin"] = "https://social-graph.localhost:7443",
        ["ClientId"] = ServiceAuthentication.ContentServiceClientId,
        ["ClientSecret"] = contentServiceSecret,
    };
    content["Broker"] = new JsonObject
    {
        ["Host"] = "rabbitmq",
        ["Port"] = 5671,
        ["VirtualHost"] = "/",
        ["Username"] = "ourspace_content_pub",
        ["Password"] = rabbitContentSecret,
        ["Tls"] = true,
        ["CaCertificatePath"] = "/run/secrets/ca.crt",
        ["Exchange"] = ContentEventTypes.Exchange,
    };
    WriteNode(contentPath, content);

    var tlsPath = Path.Combine(directory, "tls.crt");
    using var current = X509Certificate2.CreateFromPem(File.ReadAllText(tlsPath));
    if (!current.MatchesHostname("content.localhost") || !current.MatchesHostname("rabbitmq") ||
        !current.MatchesHostname("social-graph.localhost") || !current.MatchesHostname("content-api.localhost"))
    {
        var password = identity["Identity"]!["SigningCertificatePassword"]!.GetValue<string>();
        using var ca = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(directory, "ca.pfx"), password, X509KeyStorageFlags.Exportable);
        IssueTls(directory, ca);
        Console.WriteLine("TLS certificate reissued by the existing local CA to add content.localhost, content-api.localhost, rabbitmq and social-graph.localhost.");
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
    await ProvisionBrokerUserAsync(http, admin.VirtualHost, admin.SocialGraphPublisher,
        configure: "^$",
        write: "^" + Regex.Escape(admin.SocialGraphExchange) + "$",
        read: "^$");
    await ProvisionBrokerUserAsync(http, admin.VirtualHost, admin.ContentPublisher,
        configure: "^$",
        write: "^" + Regex.Escape(admin.ContentExchange) + "$",
        read: "^$");

    await using var connection = await RabbitMqConnections.ConnectAsync(broker, "ourspace-deployment", CancellationToken.None);
    await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken.None);
    await RabbitMqTopology.ProvisionAccountLifecycleAsync(channel, broker, CancellationToken.None);
    await RabbitMqTopology.ProvisionSocialGraphAsync(channel, admin.SocialGraphExchange, CancellationToken.None);
    await RabbitMqTopology.ProvisionSocialGraphAsync(channel, admin.ContentExchange, CancellationToken.None);
    Console.WriteLine("RabbitMQ users, permissions and account-lifecycle/social-graph/content topology provisioned.");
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
    foreach (var name in new[] { "app.localhost", "identity.localhost", "profiles.localhost", "social-graph.localhost", "content-api.localhost", "content.localhost", "rabbitmq", "mailpit", "localhost" }) names.AddDnsName(name);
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
static string Connection(string service, string database, string username, string password) =>
    new NpgsqlConnectionStringBuilder { Host = service + "-db", Database = database, Username = username, Password = password }.ConnectionString;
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
        public string SocialGraphExchange { get; set; } = SocialGraphEventTypes.Exchange;
        public string ContentExchange { get; set; } = ContentEventTypes.Exchange;
        public BrokerUser IdentityPublisher { get; set; } = new();
        public BrokerUser ProfilesConsumer { get; set; } = new();
        public BrokerUser BffConsumer { get; set; } = new();
        public BrokerUser SocialGraphPublisher { get; set; } = new();
        public BrokerUser ContentPublisher { get; set; } = new();
    }

    public sealed class BrokerUser
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}
