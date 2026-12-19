#if FOOTBALL_READY
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Unity.Cinemachine;
using System;

namespace FootballSim.Unity
{
    public sealed class KickOff : MonoBehaviour
    {
        public Athlete[] athletes;
        public Transform ball;
        public CinemachineCamera[] rigs;
        public MatchAudio sound;
        readonly Controls one = new(false), two = new(true);
        readonly string[] clubs =
        {
            "Harbour",
            "Atlas",
            "Union",
            "Rovers"
        };
        readonly Color[] colors =
        {
            new(.06f, .39f, 1),
            new(1, .21f, .12f),
            new(1, .76f, .05f),
            new(.76f, .18f, 1)
        };
        readonly string[] formations =
        {
            "4 – 3 – 3",
            "4 – 4 – 2",
            "3 – 5 – 2"
        };
        readonly int[] team =
        {
            0,
            1
        }, shape =
        {
            0,
            0
        };
        Match match;
        OnlineMatch online;
        bool local, paused, fullLength;
        double bank;
        int view;
        Vector3 focus;
        VisualElement menu, root;
        Label score, status;
        static Color ink = new(.025f, .054f, .11f, .96f), mint = new(.35f, 1, .76f);
        void Start()
        {
            Application.targetFrameRate = 120;
            root = GetComponent<UIDocument>().rootVisualElement;
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;
            root.style.flexGrow = 1;
            score = Text("", 23, Color.white);
            score.style.position = Position.Absolute;
            score.style.top = 28;
            score.style.left = 32;
            score.style.backgroundColor = ink;
            score.style.paddingLeft = 22;
            score.style.paddingRight = 22;
            status = Text("", 20, mint);
            status.style.position = Position.Absolute;
            status.style.bottom = 28;
            status.style.backgroundColor = ink;
            root.Add(score);
            root.Add(status);
            Setup();
        }

        static Label Text(string value, int size, Color color)
        {
            var l = new Label(value);
            l.style.color = color;
            l.style.fontSize = size;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.height = size + 26;
            return l;
        }

        void Panel(string title)
        {
            menu?.RemoveFromHierarchy();
            menu = new VisualElement();
            menu.style.width = 540;
            menu.style.backgroundColor = ink;
            menu.style.paddingLeft = 28;
            menu.style.paddingRight = 28;
            menu.style.paddingTop = 16;
            menu.style.paddingBottom = 24;
            menu.style.borderTopWidth = 5;
            menu.style.borderTopColor = mint;
            menu.Add(Text(title, 34, Color.white));
            root.Add(menu);
        }

        void Button(string text, Action click, bool primary = false)
        {
            var b = new Button(click)
            {
                text = text
            };
            b.style.height = 47;
            b.style.fontSize = 18;
            b.style.marginTop = 6;
            b.style.backgroundColor = primary ? mint : new Color(.108f, .17f, .26f);
            b.style.color = primary ? ink : Color.white;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.RegisterCallback<MouseEnterEvent>(_ => b.style.opacity = .78f);
            b.RegisterCallback<MouseLeaveEvent>(_ => b.style.opacity = 1);
            menu.Add(b);
        }

        void Setup()
        {
            match = null;
            online = null;
            paused = false;
            score.style.display = status.style.display = DisplayStyle.None;
            Panel("KICK OFF");
            Button(local ? "LOCAL   /   PLAYER vs PLAYER" : "OFFLINE   /   PLAYER vs CPU", () =>
            {
                local = !local;
                Setup();
            });
            for (int t = 0; t < 2; t++)
            {
                int i = t;
                Button((i == 0 ? "HOME" : "AWAY") + "     " + clubs[team[i]].ToUpper(), () =>
                {
                    do team[i] = (team[i] + 1) % clubs.Length;
                    while (team[i] == team[1 - i]);
                    Setup();
                });
                Button("Formation     " + formations[shape[i]], () =>
                {
                    shape[i] = (shape[i] + 1) % 3;
                    Setup();
                });
            }

            Button(fullLength ? "45 min halves" : "3 min halves", () =>
            {
                fullLength = !fullLength;
                Setup();
            });
            Button("PLAY MATCH", Begin, true);
            menu.Add(Text("C   Camera       Esc   Pause       Enter   Play", 14, mint));
        }

        void Begin()
        {
            StartMatch(new Match(318, (Shape)shape[0], (Shape)shape[1], fullLength ? 2700 : 180, true, team[0], team[1]));
        }

        public void Connect(IEosSession session, Match initial, int home, int away)
        {
            online = new OnlineMatch(session, initial);
            team[0] = home;
            team[1] = away;
            local = false;
            StartMatch(online.World);
        }

        void StartMatch(Match game)
        {
            match = game;
            bank = 0;
            paused = false;
            menu.RemoveFromHierarchy();
            score.style.display = status.style.display = DisplayStyle.Flex;
            for (int i = 0; i < 22; i++)
                athletes[i].Kit(i % 11 == 0 ? (i == 0 ? Color.green : Color.cyan) : colors[team[i / 11]]);
            focus = Vector3.zero;
            one.Consume();
            two.Consume();
            Show();
        }

        void Resume()
        {
            paused = false;
            menu.RemoveFromHierarchy();
        }

        void Update()
        {
            var k = Keyboard.current;
            var pad = Gamepad.current;
            bool confirm = k?.enterKey.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true;
            if (match == null)
            {
                if (confirm)
                    Begin();
                return;
            }

            if (match.State == Phase.Finished)
            {
                if (confirm)
                    Setup();
                return;
            }

            if ((k?.escapeKey.wasPressedThisFrame == true || confirm) && online == null)
            {
                if (paused)
                    Resume();
                else
                {
                    paused = true;
                    Panel("PAUSED");
                    Button("Resume", Resume, true);
                    Button("Leave match", Setup);
                }

                return;
            }

            if (paused)
                return;
            if (k?.cKey.wasPressedThisFrame == true || pad?.selectButton.wasPressedThisFrame == true)
                view = (view + 1) % 3;
            one.Sample(local);
            if (local)
                two.Sample(true);
            bank += Math.Min(.25, Time.deltaTime);
            while (bank >= 1d / 120 && match.State != Phase.Finished)
            {
                bank -= 1d / 120;
                var state = match.State;
                int goals = match.Teams[0].Goals + match.Teams[1].Goals;
                if (online == null)
                    match.Step(one.Read(), local ? two.Read() : (Command? )null);
                else
                {
                    online.Step(one.Read());
                    match = online.World;
                }

                var p = match.Players[match.Last];
                if (p.LastAction == match.Tick)
                    (p.Team == 0 ? one : two).Consume();
                sound.Play(match, state, goals);
            }

            Show();
            if (match.State == Phase.Finished)
            {
                Panel("FULL TIME");
                menu.Add(Text(score.text, 20, mint));
                Button("Back to Kick Off", Setup, true);
            }
        }

        void Show()
        {
            var a = match.Teams[0];
            var b = match.Teams[1];
            int clock = (int)(match.Minute * 60);
            string pens = a.Kicks + b.Kicks > 0 ? $"    PEN  {a.Penalties} – {b.Penalties}" : "";
            score.text = $"{clock / 60:00}:{clock % 60:00}     {clubs[team[0]]}   {a.Goals}  –  {b.Goals}   {clubs[team[1]]}" + pens;
            status.text = match.State == Phase.Shootout ? "    PENALTIES    Aim up/down and shoot   •   Keeper moves up/down    " : $"    {match.State.ToString().ToUpper()}     /     {rigs[view].name}    " + (match.Remaining < match.Added ? "+ ADDED TIME    " : "");
            foreach (var p in match.Players)
                athletes[p.Id].Render(p, match.Tick, p.Id == match.Selected[p.Team] && (p.Team == 0 || local || online != null));
            var bpos = match.Ball.P;
            ball.position = new Vector3(bpos.X, match.Ball.H, bpos.Y);
            var velocity = match.Ball.Velocity;
            ball.Rotate(new Vector3(velocity.Y, match.Ball.Spin * .11f, -velocity.X) * (Time.deltaTime * Mathf.Rad2Deg / .11f), Space.World);
            var target = ball.position + new Vector3(velocity.X, 0, velocity.Y) * .19f;
            target.x = Mathf.Clamp(target.x, -49, 49);
            target.y = 0;
            focus = Vector3.Lerp(focus, target, 1 - Mathf.Exp(-6 * Time.deltaTime));
            for (int i = 0; i < 3; i++)
            {
                rigs[i].Priority = i == view ? 20 : 0;
                Vector3 offset = i == 0 ? new Vector3(-focus.x * .19f, 26, -35) : i == 1 ? new Vector3(-focus.x * .12f, 17, -24) : new Vector3(-match.Direction(0) * 14, 7, -3);
                var tr = rigs[i].transform;
                tr.position = focus + offset;
                tr.LookAt(focus);
            }
        }
    }
}
#endif
