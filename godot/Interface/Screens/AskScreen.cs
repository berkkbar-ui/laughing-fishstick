using System;

// One more question before something is lost.
internal sealed class AskScreen(Menu menu) : Screen(menu)
{
    private string question = "", detail = "", yes = "";
    private Action act = () => { };
    public override float Cover => .72f;
    // The answer that loses nothing.
    public override int First => 1;

    public void Put(string question, string detail, string yes, Action act) => (this.question, this.detail, this.yes, this.act) = (question, detail, yes, act);

    public override void Build()
    {
        Button(452, 510, 348, 76, yes, act);
        Button(800, 510, 348, 76, "Stay", Menu.Leave, true);
    }

    public override void Behind()
    {
        Paint.Panel(452, 318, 696, 192, Palette.Slate);
        Paint.Text(question, 484, 398, 50, Palette.Paper, 0, Painter.Title);
        Paint.Text(detail, 484, 444, 25, Palette.Pale);
    }
}
