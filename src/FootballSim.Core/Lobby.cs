using System;
using System.Collections.Generic;

namespace FootballSim
{
    // How far a lobby has come: signing in, signed in, opening one, waiting in it, looking for one, joining it, both there.
    public enum LobbyStage { Idle, SigningIn, Ready, Opening, Waiting, Searching, Joining, Together, Failed }

    // A service where two players can meet, whoever provides it. Nothing here waits: each step answers later, from within Tick, with the
    // trouble it had or null. A lobby and a member are known by names of the service's own.
    public interface ILobbyService : IDisposable
    {
        void Tick();
        void SignIn(Action<string?> answer);
        // A lobby for two, which nobody can find yet.
        void Create(Action<string, string?> answer);
        // From now on others find it by this code.
        void Publish(string lobby, string code, Action<string?> answer);
        // The lobby with this code, or none.
        void Find(string code, Action<string?, string?> answer);
        // Into a lobby that was found last. The answer names the member who opened it.
        void Enter(string lobby, Action<string, string?> answer);
        // Out of a lobby. One of our own ends with that.
        void Quit(string lobby, bool own);
        // Somebody else has come into a lobby, or it has lost a member, which may be ourselves: the lobby, the member, and whether he came.
        Action<string, string, bool> Moved { set; }
        IChannel Connect(string member);
        void Disconnect(string member);
    }

    // Where two players meet by a code. Call Tick often and look at the stage.
    // Whoever leaves can start again at once, while the service is still busy with what he has called off. So every attempt has a number: an
    // answer to an older one changes nothing, and a lobby that it brings is given back.
    public sealed class Lobby(ILobbyService service) : IDisposable
    {
        private int attempt;
        private bool signedIn;
        private string? lobby, other;

        public LobbyStage Stage { get; private set; }
        // Why the stage is Failed, or why it is Ready again after looking for a code.
        public string Trouble { get; private set; } = "";
        // Whether we are the one who opened it.
        public bool Hosting { get; private set; }
        // Whether the other member has left again.
        public bool Alone { get; private set; }
        // The line to the other member once both are there.
        public IChannel? Channel { get; private set; }

        public void Tick() => service.Tick();

        public void SignIn()
        {
            if (Stage == LobbyStage.SigningIn) return;
            Stage = LobbyStage.SigningIn;
            service.Moved = Moved;
            service.SignIn(trouble =>
            {
                signedIn = trouble == null;
                if (trouble != null) Fail(trouble); else Stage = LobbyStage.Ready;
            });
        }

        // Opens a lobby that others find by its code.
        public void Open(string code)
        {
            int mine = Begin(LobbyStage.Opening, hosting: true);
            service.Create((made, trouble) =>
            {
                if (mine != attempt)
                {
                    if (trouble == null) service.Quit(made, own: true);
                    return;
                }
                if (trouble != null) { Fail(trouble); return; }
                lobby = made;
                service.Publish(made, code, trouble =>
                {
                    if (mine != attempt) return;
                    if (trouble != null) Fail(trouble);
                    else if (Stage == LobbyStage.Opening) Stage = LobbyStage.Waiting;
                });
            });
        }

        // Looks for the lobby with this code and joins it. If there is none, the stage is Ready again and Trouble says so.
        public void Join(string code)
        {
            int mine = Begin(LobbyStage.Searching, hosting: false);
            service.Find(code, (found, trouble) =>
            {
                if (mine != attempt) return;
                if (trouble != null) { Fail(trouble); return; }
                if (found == null) { (Stage, Trouble) = (LobbyStage.Ready, "no such match"); return; }
                Stage = LobbyStage.Joining;
                service.Enter(found, (host, trouble) =>
                {
                    if (mine != attempt)
                    {
                        if (trouble == null) service.Quit(found, own: false);
                        return;
                    }
                    if (trouble != null) { Fail(trouble); return; }
                    lobby = found;
                    Meet(host);
                });
            });
        }

        // Out of the lobby, or out of the attempt to get into one, and ready for the next.
        public void Leave()
        {
            attempt++;
            if (other != null) service.Disconnect(other);
            if (lobby != null) service.Quit(lobby, Hosting);
            (lobby, other, Channel, Trouble, Alone) = (null, null, null, "", false);
            if (signedIn) Stage = LobbyStage.Ready;
        }

        // The guest has gone. The host waits on in the same lobby, where the same code leads.
        public void Await()
        {
            if (!Hosting || !Alone) return;
            service.Disconnect(other!);
            (other, Channel, Alone, Stage) = (null, null, false, LobbyStage.Waiting);
        }

        public void Dispose()
        {
            Leave();
            service.Dispose();
        }

        private int Begin(LobbyStage stage, bool hosting)
        {
            Leave();
            (Stage, Hosting) = (stage, hosting);
            return attempt;
        }

        private void Moved(string where, string who, bool there)
        {
            if (where != lobby) return;
            if (there) Meet(who);
            else Alone = true;
        }

        private void Meet(string who)
        {
            (other, Alone, Stage) = (who, false, LobbyStage.Together);
            Channel = service.Connect(who);
        }

        private void Fail(string trouble) => (Stage, Trouble) = (LobbyStage.Failed, trouble);
    }
}
