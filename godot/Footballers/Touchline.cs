using Godot;
using FootballSim;
using System;
using System.Linq;

// The coaches and substitutes in front of the main stand. They only watch: they rise for a goal, suffer after a miss, and late in the match two of
// each side warm up. They live in the present, also while a replay is shown.
internal sealed class Touchline
{
    // How many sit on each bench, the first two of whom warm up, and where: across from the middle of the pitch, and from the middle of the bench.
    private const int Seated = 5;
    private const float Bench = 14, Row = -39.42f, Edge = -36.45f, Lane = -36.9f, WarmUp = 55;
    private static readonly float[] Places = [-3.15f, 2.25f, -2.25f, .45f, 3.15f];
    private readonly Athlete[] people = new Athlete[2 * (1 + Seated)];
    private readonly Vector3[] place = new Vector3[2 * (1 + Seated)];
    private readonly float[] pace = new float[2 * (1 + Seated)], heading = new float[2 * (1 + Seated)], stride = new float[2 * (1 + Seated)];
    private Match match = null!;
    private bool warming;
    // Seconds since the last goal and the last chance, and which side they made happy.
    private float time, goalAge, chanceAge;
    private int goalFor, chanceFor;

    // Everybody but the coaches can be left out for the sake of speed.
    public bool Full = true;
    public Athlete Coach(int team) => people[team];

    public Touchline(Node3D parent)
    {
        for (int i = 0; i < people.Length; i++) people[i] = new Athlete(parent, Tape.People + i);
    }

    private static int Side(int i) => i < 2 ? i : (i - 2) / Seated;

    // known: the match as far as it is certain.
    public void Load(Match known, Fixture fixture, Texture2D letters)
    {
        match = known;
        (warming, goalAge, chanceAge, time) = (false, 99, 99, 0);
        known.Happened += Hear;
        for (int i = 0; i < people.Length; i++)
        {
            var (shirt, night) = (fixture.Club(Side(i)).Shirt, new Color("14171d"));
            // Those who can come on, but the goalkeeper stays inside.
            if (i >= 2) people[i].Become(fixture.Teams[Side(i)].Club, fixture.Teams[Side(i)].Bench[1 + (i - 2) % Seated].Number);
            else people[i].Become(-1, i, Athlete.Stranger(fixture, 3 + i));
            people[i].Kit(null, null, letters, false, i < 2 ? new(night, shirt.Lerp(night, .35f), i, true) : new(shirt.Lerp(night, .45f), night, Side(i), false));
            (place[i], pace[i], heading[i]) = (Seat(i), 0, Mathf.Pi);
        }
    }

    private static Vector3 Seat(int i)
    {
        float middle = Side(i) == 0 ? -Bench : Bench;
        return i < 2 ? new(middle, 0, Edge) : new(middle + Places[(i - 2) % Seated], 0, Row);
    }

    private void Hear(Incident e)
    {
        int team = e.Player / 11;
        if (e.Kind == Moment.Goal) (goalAge, goalFor) = (0, match.OwnGoal ? 1 - team : team);
        else if (e.Kind is Moment.Miss or Moment.Save) (chanceAge, chanceFor) = (0, e.Kind == Moment.Miss ? 1 - team : team);
    }

    public void Show(float dt, Camera3D camera, Vector3 ball)
    {
        (time, goalAge, chanceAge) = (time + dt, goalAge + dt, chanceAge + dt);
        // They leave the bench while nobody looks.
        if (!warming && match.Minute >= WarmUp && !Enumerable.Range(2, people.Length - 2).Any(i => Runs(i) && camera.IsPositionInFrustum(place[i])))
        {
            warming = true;
            for (int i = 2; i < people.Length; i++)
                if (Runs(i)) place[i] = new(place[i].X * 1.7f, 0, Lane - .8f * ((i - 2) % Seated));
        }
        for (int i = 0; i < people.Length; i++)
        {
            bool goal = goalAge < 6, happy = goal && goalFor == Side(i), up = i < 2 || warming && Runs(i);
            float late = .15f + i * 7 % 5 * .09f, age = goalAge - late;
            var body = up ? Walk(i, dt, ball, goal && age > 0) : BodyFrame.Standing(place[i], Mathf.Pi);
            float gaze = Mathf.Clamp(Mathf.AngleDifference(body.Heading, Mathf.Atan2(place[i].X - ball.X, place[i].Z - ball.Z)), -1.1f, 1.1f);
            body = body with { Gaze = gaze };
            if (goal && age > 0) body = happy ? body with { Cheer = age, Gesture = i < 2 ? Gesture.Fists : Gesture.None } : i < 2 || i % 2 == 0 ? body with { Gloom = age } : body;
            // A coach throws up his arms when a chance is gone, and now and then he tells them where to go.
            else if (i < 2 && chanceAge is > .3f and < 3 && chanceFor != i) body = body with { Gloom = chanceAge - .3f };
            else if (i < 2 && Mathf.PosMod(time + i * 7, 17) < 2.2f) body = body with { Gesture = Gesture.Point };
            else if (i < 2 && body.Speed == 0) body = body with { Gesture = Rests[Mathf.PosMod((int)(time / 23) + i, Rests.Length)] };
            if (!up && !happy) body = body with { Gesture = Gesture.Sit };
            // Only a jump of joy takes them off the bench, in front of which there is just room to stand.
            if (!up && happy) body = body with { Position = place[i] + Vector3.Back * .62f * Mathf.SmoothStep(0, .35f, age) };
            if (i >= 2 && !Full || !camera.IsPositionInFrustum(place[i] + Vector3.Up)) people[i].Visible(false);
            else people[i].Render(body, time, 0, people);
        }
    }

    private static readonly Gesture[] Rests = [Gesture.Fold, Gesture.Akimbo, Gesture.None];

    private static bool Runs(int i) => i >= 2 && (i - 2) % Seated < 2;

    // A coach strolls along his area with the play. Those who warm up jog along the boards and back.
    private BodyFrame Walk(int i, float dt, Vector3 ball, bool stop)
    {
        float middle = Side(i) == 0 ? -Bench : Bench, want;
        if (i < 2)
        {
            float to = middle + Mathf.Clamp((ball.X - middle) * .12f, -4, 4) - place[i].X;
            want = stop || Mathf.Abs(to) < (Mathf.Abs(pace[i]) > .1f ? .2f : 1.6f) ? 0 : Mathf.Sign(to) * 1.25f;
        }
        else
        {
            float way = pace[i] == 0 ? 1 : Mathf.Sign(pace[i]), off = place[i].X - middle * 2.1f;
            want = stop ? 0 : (Mathf.Abs(off) > 10 && Mathf.Sign(off) == way ? -way : way) * (2.7f + .2f * (i % 2));
        }
        pace[i] = Mathf.MoveToward(pace[i], want, dt * 3);
        place[i].X += pace[i] * dt;
        float speed = Mathf.Abs(pace[i]), look = speed > .4f ? pace[i] > 0 ? -Mathf.Pi / 2 : Mathf.Pi / 2 : Mathf.Atan2(place[i].X - ball.X, place[i].Z - ball.Z);
        heading[i] += Mathf.Clamp(Mathf.AngleDifference(heading[i], look), -5 * dt, 5 * dt);
        if (speed > .2f) stride[i] = Mathf.PosMod(stride[i] + dt * Mathf.Pi * speed / MathGame.StepLength(speed), Mathf.Tau);
        return BodyFrame.Standing(place[i], heading[i]) with { Speed = speed, Course = speed > .1f ? pace[i] > 0 ? -Mathf.Pi / 2 : Mathf.Pi / 2 : heading[i], Stride = stride[i] };
    }

    public void Hide()
    {
        foreach (var who in people) who.Visible(false);
    }
}
