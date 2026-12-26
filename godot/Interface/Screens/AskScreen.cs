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
        Paint.Glass(452, 290, 696, 324, 16);
        Paint.Icon(Icon.Warning, 800, 342, 48, Palette.Warning);
        Paint.Text(question.ToUpperInvariant(), 452, 414, 52, Palette.Ice, 696, Painter.Head);
        Paint.Text(detail, 452, 454, 19, Palette.Muted, 696, Painter.Medium);
    }
}
