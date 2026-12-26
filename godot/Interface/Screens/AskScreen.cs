using System;

// One more question before something is lost.
internal sealed class AskScreen(Menu menu) : Screen(menu)
{
    private string question = "", detail = "", yes = "";
    private Action act = () => { };
    public override float Cover => .7f;
    public override bool Dark => true;
    // The answer that loses nothing.
    public override int First => 1;

    public void Put(string question, string detail, string yes, Action act) => (this.question, this.detail, this.yes, this.act) = (question, detail, yes, act);

    public override void Build()
    {
        Button(484, 498, 308, 72, yes, act);
        Button(808, 498, 308, 72, "Stay", Menu.Leave, true);
    }

    public override void Behind()
    {
        Paint.Sheet(452, 330, 696, 272);
        Paint.Text(question, 484, 398, 38, Palette.Ink, 0, Painter.Title);
        Paint.Text(detail, 484, 440, 19, Palette.Quiet, 0, Painter.Plain);
    }
}
