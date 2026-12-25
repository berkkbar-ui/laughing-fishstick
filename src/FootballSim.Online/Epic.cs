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

// One player at Epic Online Services: signs in without an account, opens a lobby for two or finds one by its code, and hands
// over a channel to the other member. Call Tick often. Nothing here waits.
public sealed class EpicPlayer : ILobby
{
    private const string Bucket = "match", Code = "CODE", Version = "PROTOCOL", Socket = "match";
    private static bool running;
    private readonly PlatformInterface platform;
    private readonly ulong members, expiry;
    private ulong requests;
    private readonly string name;
    private ProductUserId? me, other;
    private string lobby = "";

    public LobbyStage Stage { get; private set; }
    // The step that failed and Epic's own word for the reason.
    public string Trouble { get; private set; } = "";
    public string LobbyCode { get; private set; } = "";
    public bool Hosting { get; private set; }
    public bool Alone { get; private set; }
    public IChannel? Channel { get; private set; }

    static EpicPlayer() => NativeLibrary.SetDllImportResolver(typeof(EpicPlayer).Assembly, (wanted, assembly, _) =>
    {
        if (wanted != Library.NAME) return 0;
        bool arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        string file = OperatingSystem.IsWindows() ? arm ? "EOSSDK-Win64-Shippingarm64.dll" : "EOSSDK-Win64-Shipping.dll" : OperatingSystem.IsMacOS() ? "libEOSSDK-Mac-Shipping.dylib"
            : arm ? "libEOSSDK-LinuxArm64-Shipping.so" : "libEOSSDK-Linux-Shipping.so";
        string beside = Path.Combine(Path.GetDirectoryName(assembly.Location) ?? "", file);
        return NativeLibrary.Load(File.Exists(beside) ? beside : Path.Combine(AppContext.BaseDirectory, file));
    });

    public EpicPlayer(Keys keys, string name, string folder, Action<string>? log = null)
    {
        this.name = name;
        if (!running)
        {
            var start = new InitializeOptions { ProductName = "Football Kick Off", ProductVersion = "1" };
            Must(PlatformInterface.Initialize(ref start), "start");
            running = true;
            LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Warning);
            if (log != null) LoggingInterface.SetCallback((ref LogMessage m) => log(keys.Clean($"{m.Category}: {m.Message}")));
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
        p2p.SetRelayControl(ref relay);
        var member = new AddNotifyLobbyMemberStatusReceivedOptions();
        members = platform.GetLobbyInterface().AddNotifyLobbyMemberStatusReceived(ref member, null, (ref LobbyMemberStatusReceivedCallbackInfo i) => Changed(i));
        var auth = new AddNotifyAuthExpirationOptions();
        expiry = platform.GetConnectInterface().AddNotifyAuthExpiration(ref auth, null, (ref AuthExpirationCallbackInfo _) => Login(again: true));
    }

    public void Tick() => platform.Tick();

    // With the identity of this device, which Epic makes up and which says nothing about the person.
    public void SignIn()
    {
        if (me != null && platform.GetConnectInterface().GetLoginStatus(me) == LoginStatus.LoggedIn)
        {
            Stage = LobbyStage.Ready;
            return;
        }
        Stage = LobbyStage.SigningIn;
        var options = new CreateDeviceIdOptions { DeviceModel = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "Mac" : "Linux" };
        platform.GetConnectInterface().CreateDeviceId(ref options, null, (ref CreateDeviceIdCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            // The device keeps its identity from one start of the game to the next.
            if (i.ResultCode is Result.Success or Result.DuplicateNotAllowed) Login(again: false);
            else Fail("device ID", i.ResultCode);
        });
    }

    private void Login(bool again)
    {
        var options = new LoginOptions
        {
            Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken, Token = null },
            UserLoginInfo = new UserLoginInfo { DisplayName = name }
        };
        platform.GetConnectInterface().Login(ref options, null, (ref LoginCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            if (i.ResultCode == Result.Success) { if (!again) SignedIn(i.LocalUserId); }
            else if (i.ResultCode == Result.InvalidUser)
            {
                // The first time this device is seen.
                var create = new CreateUserOptions { ContinuanceToken = i.ContinuanceToken };
                platform.GetConnectInterface().CreateUser(ref create, null, (ref CreateUserCallbackInfo c) =>
                {
                    if (!Common.IsOperationComplete(c.ResultCode)) return;
                    if (c.ResultCode == Result.Success) SignedIn(c.LocalUserId); else Fail("new player", c.ResultCode);
                });
            }
            else if (!again) Fail("sign in", i.ResultCode);
        });
    }

    private void SignedIn(ProductUserId id)
    {
        (me, Stage) = (id, LobbyStage.Ready);
        if (requests != 0) return;
        var request = new AddNotifyPeerConnectionRequestOptions { LocalUserId = id };
        requests = platform.GetP2PInterface().AddNotifyPeerConnectionRequest(ref request, null, (ref OnIncomingConnectionRequestInfo i) => Accept(i.RemoteUserId));
    }

    // Opens a lobby that others find by its code.
    public void Open(string code)
    {
        (Stage, Hosting, LobbyCode, Alone) = (LobbyStage.Opening, true, code, true);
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
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            if (i.ResultCode != Result.Success) { Fail("create a lobby", i.ResultCode); return; }
            lobby = i.LobbyId;
            Describe();
        });
    }

    private void Describe()
    {
        var lobbies = platform.GetLobbyInterface();
        var options = new UpdateLobbyModificationOptions { LobbyId = lobby, LocalUserId = me };
        var result = lobbies.UpdateLobbyModification(ref options, out var change);
        if (result != Result.Success) { Fail("describe the lobby", result); return; }
        foreach (var data in new[] { Attribute(Code, LobbyCode), Attribute(Version, Netplay.Protocol.ToString()) })
        {
            var add = new LobbyModificationAddAttributeOptions { Attribute = data, Visibility = LobbyAttributeVisibility.Public };
            change.AddAttribute(ref add);
        }
        var update = new UpdateLobbyOptions { LobbyModificationHandle = change };
        lobbies.UpdateLobby(ref update, null, (ref UpdateLobbyCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            change.Release();
            if (i.ResultCode is not (Result.Success or Result.NoChange)) Fail("describe the lobby", i.ResultCode);
            else if (Stage == LobbyStage.Opening) Stage = LobbyStage.Waiting;
        });
    }

    private static AttributeData Attribute(string key, string value) => new() { Key = key, Value = new AttributeDataValue { AsUtf8 = value } };

    // Looks for the lobby with this code and joins it. If there is none, the stage is Ready again and Trouble says so.
    public void Join(string code)
    {
        (Stage, Hosting, LobbyCode, Trouble) = (LobbyStage.Searching, false, code, "");
        var options = new CreateLobbySearchOptions { MaxResults = 1 };
        var result = platform.GetLobbyInterface().CreateLobbySearch(ref options, out var search);
        if (result != Result.Success) { Fail("search", result); return; }
        foreach (var data in new[] { Attribute(LobbyInterface.SEARCH_BUCKET_ID, Bucket), Attribute(Code, code), Attribute(Version, Netplay.Protocol.ToString()) })
        {
            var by = new LobbySearchSetParameterOptions { Parameter = data, ComparisonOp = ComparisonOp.Equal };
            search.SetParameter(ref by);
        }
        var find = new LobbySearchFindOptions { LocalUserId = me };
        search.Find(ref find, null, (ref LobbySearchFindCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            var first = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = 0 };
            LobbyDetails? found = null;
            if (i.ResultCode == Result.Success) search.CopySearchResultByIndex(ref first, out found);
            search.Release();
            if (i.ResultCode is not (Result.Success or Result.NotFound)) Fail("search", i.ResultCode);
            else if (found == null) (Stage, Trouble) = (LobbyStage.Ready, "no such match");
            else Enter(found);
        });
    }

    private void Enter(LobbyDetails found)
    {
        Stage = LobbyStage.Joining;
        var owner = new LobbyDetailsGetLobbyOwnerOptions();
        var host = found.GetLobbyOwner(ref owner);
        var options = new JoinLobbyOptions { LobbyDetailsHandle = found, LocalUserId = me };
        platform.GetLobbyInterface().JoinLobby(ref options, null, (ref JoinLobbyCallbackInfo i) =>
        {
            if (!Common.IsOperationComplete(i.ResultCode)) return;
            found.Release();
            if (i.ResultCode != Result.Success) { Fail("join", i.ResultCode); return; }
            lobby = i.LobbyId;
            Meet(host);
        });
    }

    private void Changed(LobbyMemberStatusReceivedCallbackInfo i)
    {
        if (i.LobbyId != lobby) return;
        if (i.CurrentStatus == LobbyMemberStatus.Joined && i.TargetUserId != me) Meet(i.TargetUserId);
        else if (i.CurrentStatus is LobbyMemberStatus.Left or LobbyMemberStatus.Disconnected or LobbyMemberStatus.Kicked or LobbyMemberStatus.Closed) Alone = true;
    }

    private void Meet(ProductUserId with)
    {
        (other, Alone, Stage) = (with, false, LobbyStage.Together);
        Channel = new Line(platform.GetP2PInterface(), me!, with);
        Accept(with);
    }

    // Only the other member of the lobby may open a line.
    private void Accept(ProductUserId from)
    {
        if (other == null || from != other) return;
        var options = new AcceptConnectionOptions { LocalUserId = me, RemoteUserId = from, SocketId = new SocketId { SocketName = Socket } };
        platform.GetP2PInterface().AcceptConnection(ref options);
    }

    // Out of the lobby, and ready for the next.
    public void Leave()
    {
        if (other != null)
        {
            var close = new CloseConnectionOptions { LocalUserId = me, RemoteUserId = other, SocketId = new SocketId { SocketName = Socket } };
            platform.GetP2PInterface().CloseConnection(ref close);
        }
        if (lobby != "" && Hosting)
        {
            var options = new DestroyLobbyOptions { LocalUserId = me, LobbyId = lobby };
            platform.GetLobbyInterface().DestroyLobby(ref options, null, (ref DestroyLobbyCallbackInfo _) => { });
        }
        else if (lobby != "")
        {
            var options = new LeaveLobbyOptions { LocalUserId = me, LobbyId = lobby };
            platform.GetLobbyInterface().LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo _) => { });
        }
        (lobby, other, Channel, Trouble, Alone) = ("", null, null, "", false);
        if (me != null) Stage = LobbyStage.Ready;
    }

    private void Fail(string step, Result why) => (Stage, Trouble) = (LobbyStage.Failed, $"{step}: {why}");
    private static void Must(Result result, string step)
    {
        if (result != Result.Success) throw new InvalidOperationException($"{step}: {result}");
    }

    public void Dispose()
    {
        Leave();
        if (requests != 0) platform.GetP2PInterface().RemoveNotifyPeerConnectionRequest(requests);
        platform.GetLobbyInterface().RemoveNotifyLobbyMemberStatusReceived(members);
        platform.GetConnectInterface().RemoveNotifyAuthExpiration(expiry);
        platform.Tick();
        platform.Release();
    }

    // Packets to and from one player: may be lost, may overtake each other, and are never held back.
    private sealed class Line(P2PInterface p2p, ProductUserId me, ProductUserId other) : IChannel
    {
        private readonly byte[] sent = new byte[P2PInterface.MAX_PACKET_SIZE], got = new byte[P2PInterface.MAX_PACKET_SIZE];
        private SocketId socket = new() { SocketName = Socket }, from = new() { SocketName = Socket };
        private ProductUserId sender = new();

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
            p2p.SendPacket(ref options);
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
