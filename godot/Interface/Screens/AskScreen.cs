using System;

// One more question before something is lost.
internal sealed class AskScreen(Menu menu) : Screen(menu)
{
    private string question = "", detail = "", yes = "";
    private Action act = () => { };
    public override float Cover => .8f;
    // The answer that loses nothing.
    public override int First => 1;

    public void Put(string question, string detail, string yes, Action act) => (this.question, this.detail, this.yes, this.act) = (question, detail, yes, act);

    public override void Build()
    {
        Button(492, 506, 300, 68, yes, act);
        Button(808, 506, 300, 68, "Stay", Menu.Leave);
    }

    public override void Behind()
    {
        Paint.Box(452, 300, 696, 314, Palette.Panel, 6);
        Paint.Box(452, 300, 696, 6, Palette.Warning);
        Paint.Text(question.ToUpperInvariant(), 452, 382, 48, Palette.Ice, 696, Painter.Bold);
        Paint.Text(detail, 452, 436, 26, Palette.Muted, 696);
    }
}
