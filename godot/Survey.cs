using Godot;
using System.Linq;
public partial class KickOff {
    int frames;
    ulong begin;
    private void Survey(){
        if(++frames==1){StartGame(); GD.Print("SURVEY START");}
        if(frames%50==0)GD.Print("frame ",frames);if(frames==30)begin=Time.GetTicksUsec();
        if(frames==120 || frames==300){
            GD.Print("CAPTURE ",frames," tick ",match.Tick," GPU ",RenderingServer.GetVideoAdapterName()," fps ",(frames-30)*1000000.0/(Time.GetTicksUsec()-begin));
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(OS.GetUserDataDir(),"benchmark-"+frames+".png"));
        }
        if(frames==301){Pause();Preferences(Key.F1);}
        if(frames==306){SaveProof("settings");Preferences(Key.Escape);Preview();}
        if(frames==312){SaveProof("menu");StartGame();}
        if(frames==325){SaveProof("rig");audio.Stop();}
        if(frames==334)GetTree().Quit();
    }
    private void SaveProof(string name){
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(OS.GetUserDataDir(),"benchmark-"+name+".png"));
    }
    private void RigView(){
        var player=players[9];
        camera.Position=player.Position+player.Forward*3+new Vector3(1,1.1f,0);
        camera.LookAt(player.Position+Vector3.Up*.95f);
        camera.Fov=42;
        overlay.Visible=false;
    }
}