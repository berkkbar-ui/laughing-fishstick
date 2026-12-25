#nullable enable
using System.Reflection;
using System.Runtime.InteropServices;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.Logging;
using Epic.OnlineServices.P2P;
using Epic.OnlineServices.Platform;

namespace FootballSim.Online;

// What identifies the game to Epic. A build takes them from the environment of the machine that makes it, because the game ships with them. The
// repository does not hold them. The client they belong to may do no more than what a player may: meet others and talk to them.
public readonly record struct Keys(string Product, string Sandbox, string Deployment, string Client, string Secret)
{
    private static readonly string[] Names = ["EOS_PRODUCT_ID", "EOS_SANDBOX_ID", "EOS_DEPLOYMENT_ID", "EOS_CLIENT_ID", "EOS_CLIENT_SECRET"];

    // The names of the variables that are missing or empty.
    public static string[] Missing => [.. Names.Where(n => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(n)))];
    public static Keys FromEnvironment()
    {
        string[] v = [.. Names.Select(n => (Environment.GetEnvironmentVariable(n) ?? "").Trim())];
        return new(v[0], v[1], v[2], v[3], v[4]);
    }

    // Those that this build was made with.
    public static Keys Shipped
    {
        get
        {
            var marks = typeof(Keys).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key, a => a.Value ?? "");
            string[] v = [.. Names.Select(n => marks.GetValueOrDefault(n, "").Trim())];
            return new(v[0], v[1], v[2], v[3], v[4]);
        }
    }

    public bool Complete => Product != "" && Sandbox != "" && Deployment != "" && Client != "" && Secret != "";

    // A message without any of them.
    public string Clean(string text)
    {
        foreach (string key in new[] { Product, Sandbox, Deployment, Client, Secret })
            if (key.Length > 0) text = text.Replace(key, "***", StringComparison.OrdinalIgnoreCase);
        return text;
    }
}

// One player at Epic Online Services: signs in without an account, meets others in lobbies for two and exchanges packets with them. Epic allows
// one start and one end per process, so make one player and dispose of it when the game closes.
public sealed class EpicPlayer : ILobbyService
{
    private const string Bucket = "match", Code = "CODE", Version = "PROTOCOL", Socket = "match";
    private static bool running;
    private readonly PlatformInterface platform;
    private readonly ulong members, expiry;
    private ulong requests;
    private readonly string name;
    private readonly Action<string> log;
    private ProductUserId? me, other;
    // The lobby that was found last, which joining asks for.
    private LobbyDetails? found;

    public Action<string, string, bool> Moved { private get; set; } = (_, _, _) => { };

    static EpicPlayer() => NativeLibrary.SetDllImportResolver(typeof(EpicPlayer).Assembly, (wanted, assembly, _) =>
    {
        if (wanted != Library.NAME) return 0;
        bool arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        string file = OperatingSystem.IsWindows() ? arm ? "EOSSDK-Win64-Shippingarm64.dll" : "EOSSDK-Win64-Shipping.dll" : OperatingSystem.IsMacOS() ? "libEOSSDK-Mac-Shipping.dylib"
            : arm ? "libEOSSDK-LinuxArm64-Shipping.so" : "libEOSSDK-Linux-Shipping.so";
        string beside = Path.Combine(Path.GetDirectoryName(assembly.Location) ?? "", file);
        return NativeLibrary.Load(File.Exists(beside) ? beside : Path.Combine(AppContext.BaseDirectory, file));
    });

    // log: hears what Epic warns of and what went wrong without standing in the player's way, on any thread and without the keys.
    public EpicPlayer(Keys keys, string name, string folder, Action<string> log)
    {
        (this.name, this.log) = (name, log);
        if (!running)
        {
            var start = new InitializeOptions { ProductName = "Football Kick Off", ProductVersion = "1" };
            Must(PlatformInterface.Initialize(ref start), "start");
            running = true;
            LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Warning);
            LoggingInterface.SetCallback((ref LogMessage m) => log(keys.Clean($"{m.Category}: {m.Message}")));
            // Epic's threads outlive .NET when the process ends without a word, and must not call back then.
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { if (running) LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Off); };
        }
        Directory.CreateDirectory(folder);
        var options = new Options
        {
            ProductId = keys.Product,
            SandboxId = keys.Sandbox,
            DeploymentId = keys.Deployment,
            ClientCredentials = new ClientCredentials { ClientId = keys.Client, ClientSecret = keys.Secret },
            Flags = PlatformFlags.DisableOverlay | PlatformFlags.DisableSocialOverlay,
            CacheDirectory = folder,
            TickBudgetInMilliseconds = 2
        };
        platform = PlatformInterface.Create(ref options) ?? throw new InvalidOperationException("Epic refuses the product, sandbox, deployment or client ID");

        var p2p = platform.GetP2PInterface();
        // Relays carry the packets where routers forbid a direct line. Relaying always keeps the players' addresses from each other.
        var relay = new SetRelayControlOptions { RelayControl = RelayControl.ForceRelays };
        Must(p2p.SetRelayControl(ref relay), "relays");
        var member = new AddNotifyLobbyMemberStatusReceivedOptions();
        members = platform.GetLobbyInterface().AddNotifyLobbyMemberStatusReceived(ref member, null, (ref LobbyMemberStatusReceivedCallbackInfo i) => Changed(i));
        var auth = new AddNotifyAuthExpirationOptions();
        expiry = platform.GetConnectInterface().AddNotifyAuthExpiration(ref auth, null, (ref AuthExpirationCallbackInfo _) => Login(trouble => { if (trouble != null) log(trouble); }));
    }

    public void Tick() => platform.Tick();

    // With the identity of this device, which Epic makes up and which says nothing about the person.
    public void SignIn(Action<string?> answer)
    {
        if (me != null && platform.GetConnectInterface().GetLoginStatus(me) == LoginStatus.LoggedIn)
        {
            answer(null);
            return;
        }
        var options = new CreateDeviceIdOptions { DeviceModel = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "Mac" : "Linux" };
        platform.GetConnectInterface().CreateDeviceId(ref options, null, (ref CreateDeviceIdCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            // The device keeps its identity from one start of the game to the next.
            if (i.ResultCode is Result.Success or Result.DuplicateNotAllowed) Login(answer);
            else answer($"device ID: {i.ResultCode}");
        });
    }

    private void Login(Action<string?> answer)
    {
        var options = new LoginOptions
        {
            Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken, Token = null },
            UserLoginInfo = new UserLoginInfo { DisplayName = name }
        };
        platform.GetConnectInterface().Login(ref options, null, (ref LoginCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            if (i.ResultCode == Result.InvalidUser)
            {
                // The first time this device is seen.
                var create = new CreateUserOptions { ContinuanceToken = i.ContinuanceToken };
                platform.GetConnectInterface().CreateUser(ref create, null, (ref CreateUserCallbackInfo c) =>
                {
                    if (!Common.IsOperationComplete(c.ResultCode)) return;
                    if (c.ResultCode == Result.Success) SignedIn(c.LocalUserId);
                    answer(Trouble("new player", c.ResultCode));
                });
                return;
            }
            if (i.ResultCode == Result.Success) SignedIn(i.LocalUserId);
            answer(Trouble("sign in", i.ResultCode));
        });
    }

    private void SignedIn(ProductUserId id)
    {
        me = id;
        if (requests != 0) return;
        var request = new AddNotifyPeerConnectionRequestOptions { LocalUserId = id };
        requests = platform.GetP2PInterface().AddNotifyPeerConnectionRequest(ref request, null, (ref OnIncomingConnectionRequestInfo i) => Accept(i.RemoteUserId));
    }

    public void Create(Action<string, string?> answer)
    {
        var options = new CreateLobbyOptions
        {
            LocalUserId = me,
            MaxLobbyMembers = 2,
            PermissionLevel = LobbyPermissionLevel.Publicadvertised,
            BucketId = Bucket,
            DisableHostMigration = true,
            EnableRTCRoom = false
        };
        platform.GetLobbyInterface().CreateLobby(ref options, null, (ref CreateLobbyCallbackInfo i) =>
        {
            if (Common.IsOperationComplete(i.ResultCode)) answer(i.LobbyId, Trouble("create a lobby", i.ResultCode));
        });
    }

    public void Publish(string lobby, string code, Action<string?> answer)
    {
        var lobbies = platform.GetLobbyInterface();
        var options = new UpdateLobbyModificationOptions { LobbyId = lobby, LocalUserId = me };
        var result = lobbies.UpdateLobbyModification(ref options, out var change);
        if (result != Result.Success) { answer(Trouble("describe the lobby", result)); return; }
        foreach (var data in new[] { Attribute(Code, code), Attribute(Version, Netplay.Protocol.ToString()) })
        {
            var add = new LobbyModificationAddAttributeOptions { Attribute = data, Visibility = LobbyAttributeVisibility.Public };
            result = change.AddAttribute(ref add);
            if (result == Result.Success) continue;
            change.Release();
            answer(Trouble("describe the lobby", result));
            return;
        }
        var update = new UpdateLobbyOptions { LobbyModificationHandle = change };
        lobbies.UpdateLobby(ref update, null, (ref UpdateLobbyCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            change.Release();
            answer(i.ResultCode == Result.NoChange ? null : Trouble("describe the lobby", i.ResultCode));
        });
    }

    private static AttributeData Attribute(string key, string value) => new() { Key = key, Value = new AttributeDataValue { AsUtf8 = value } };

    public void Find(string code, Action<string?, string?> answer)
    {
        var options = new CreateLobbySearchOptions { MaxResults = 1 };
        var result = platform.GetLobbyInterface().CreateLobbySearch(ref options, out var search);
        if (result != Result.Success) { answer(null, Trouble("search", result)); return; }
        foreach (var data in new[] { Attribute(LobbyInterface.SEARCH_BUCKET_ID, Bucket), Attribute(Code, code), Attribute(Version, Netplay.Protocol.ToString()) })
        {
            var by = new LobbySearchSetParameterOptions { Parameter = data, ComparisonOp = ComparisonOp.Equal };
            result = search.SetParameter(ref by);
            if (result == Result.Success) continue;
            search.Release();
            answer(null, Trouble("search", result));
            return;
        }
        var find = new LobbySearchFindOptions { LocalUserId = me };
        search.Find(ref find, null, (ref LobbySearchFindCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            Forget();
            var first = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = 0 };
            var result = i.ResultCode == Result.Success ? search.CopySearchResultByIndex(ref first, out found) : i.ResultCode;
            search.Release();
            string? lobby = found == null ? null : Name(found);
            answer(lobby, result == Result.NotFound ? null : result == Result.Success && lobby == null ? "search: a lobby without a name" : Trouble("search", result));
        });
    }

    private static string? Name(LobbyDetails lobby)
    {
        var options = new LobbyDetailsCopyInfoOptions();
        return lobby.CopyInfo(ref options, out var info) == Result.Success ? info?.LobbyId : null;
    }

    private void Forget()
    {
        found?.Release();
        found = null;
    }

    public void Enter(string lobby, Action<string, string?> answer)
    {
        if (found == null || Name(found) != lobby) { answer("", "join: forgotten"); return; }
        var owner = new LobbyDetailsGetLobbyOwnerOptions();
        if (found.GetLobbyOwner(ref owner) is not { } host) { answer("", "join: nobody owns the lobby"); return; }
        var options = new JoinLobbyOptions { LobbyDetailsHandle = found, LocalUserId = me };
        platform.GetLobbyInterface().JoinLobby(ref options, null, (ref JoinLobbyCallbackInfo i) =>
        {
            if (Common.IsOperationComplete(i.ResultCode)) answer(host.ToString(), Trouble("join", i.ResultCode));
        });
    }

    public void Quit(string lobby, bool own)
    {
        if (own)
        {
            var options = new DestroyLobbyOptions { LocalUserId = me, LobbyId = lobby };
            platform.GetLobbyInterface().DestroyLobby(ref options, null, (ref DestroyLobbyCallbackInfo i) => Note("close the lobby", i.ResultCode));
        }
        else
        {
            var options = new LeaveLobbyOptions { LocalUserId = me, LobbyId = lobby };
            platform.GetLobbyInterface().LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo i) => Note("leave the lobby", i.ResultCode));
        }
    }

    private void Changed(LobbyMemberStatusReceivedCallbackInfo i)
    {
        bool joined = i.CurrentStatus == LobbyMemberStatus.Joined;
        if (joined && i.TargetUserId == me || i.CurrentStatus == LobbyMemberStatus.Promoted) return;
        Moved(i.LobbyId, i.TargetUserId.ToString(), joined);
    }

    public IChannel Connect(string member)
    {
        other = ProductUserId.FromString(member);
        Accept(other);
        return new Line(platform.GetP2PInterface(), me!, other, result => Note("send", result));
    }

    // Only the other member of the lobby may open a line.
    private void Accept(ProductUserId from)
    {
        if (other == null || from != other) return;
        var options = new AcceptConnectionOptions { LocalUserId = me, RemoteUserId = from, SocketId = new SocketId { SocketName = Socket } };
        Note("open the line", platform.GetP2PInterface().AcceptConnection(ref options));
    }

    public void Disconnect(string member)
    {
        var close = new CloseConnectionOptions { LocalUserId = me, RemoteUserId = ProductUserId.FromString(member), SocketId = new SocketId { SocketName = Socket } };
        Note("close the line", platform.GetP2PInterface().CloseConnection(ref close));
        other = null;
    }

    private static string? Trouble(string step, Result result) => result == Result.Success ? null : $"{step}: {result}";

    private void Note(string step, Result result)
    {
        if (Common.IsOperationComplete(result) && Trouble(step, result) is string trouble) log(trouble);
    }

    private static void Must(Result result, string step)
    {
        if (result != Result.Success) throw new InvalidOperationException($"{step}: {result}");
    }

    public void Dispose()
    {
        Forget();
        if (requests != 0) platform.GetP2PInterface().RemoveNotifyPeerConnectionRequest(requests);
        platform.GetLobbyInterface().RemoveNotifyLobbyMemberStatusReceived(members);
        platform.GetConnectInterface().RemoveNotifyAuthExpiration(expiry);
        platform.Tick();
        platform.Release();
        PlatformInterface.Shutdown();
        running = false;
    }

    // Packets to and from one player: may be lost, may overtake each other, and are never held back.
    private sealed class Line(P2PInterface p2p, ProductUserId me, ProductUserId other, Action<Result> failed) : IChannel
    {
        private readonly byte[] sent = new byte[P2PInterface.MAX_PACKET_SIZE], got = new byte[P2PInterface.MAX_PACKET_SIZE];
        private SocketId socket = new() { SocketName = Socket }, from = new() { SocketName = Socket };
        private ProductUserId sender = new();
        private Result before = Result.Success;

        public void Send(ReadOnlySpan<byte> packet)
        {
            packet.CopyTo(sent);
            var options = new SendPacketOptions
            {
                LocalUserId = me,
                RemoteUserId = other,
                SocketId = socket,
                Channel = 0,
                Data = new ArraySegment<byte>(sent, 0, packet.Length),
                // The first packets wait until the line is open.
                AllowDelayedDelivery = true,
                Reliability = PacketReliability.UnreliableUnordered
            };
            var result = p2p.SendPacket(ref options);
            // Said once and not for each of sixty packets a second.
            if (result != before) failed(result);
            before = result;
        }

        public int Receive(Span<byte> buffer)
        {
            while (true)
            {
                var options = new ReceivePacketOptions { LocalUserId = me, MaxDataSizeBytes = (uint)got.Length };
                if (p2p.ReceivePacket(ref options, ref sender, ref from, out _, new ArraySegment<byte>(got), out uint length) != Result.Success) return 0;
                if (sender != other || length == 0 || length > buffer.Length) continue;
                got.AsSpan(0, (int)length).CopyTo(buffer);
                return (int)length;
            }
        }
    }
}
