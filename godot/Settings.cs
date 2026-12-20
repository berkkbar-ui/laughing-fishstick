using Godot;
public partial class KickOff {
    bool options, listening, second;
    Key[] EditKeys=>second?away.Bindings:home.Bindings;
    int opt, quality=1;
    readonly ConfigFile prefs=new();
    const string SettingsPath="user://match.cfg";
    static readonly string[] Rows=["Graphics","Stadium","Ball & tackles","Whistle","Pass","Through ball","Loft","Shoot","Tackle","Switch"];
    void LoadPrefs(){
        prefs.Load(SettingsPath);
        quality=prefs.GetValue("mix","quality",1).AsInt32();
        audio.Crowd=prefs.GetValue("mix","crowd",.8f).AsSingle();
        audio.Effects=prefs.GetValue("mix","effects",.8f).AsSingle();
        audio.Referee=prefs.GetValue("mix","ref",.7f).AsSingle();
        for(int i=0;i<6;i++) home.Bindings[i]=(Key)prefs.GetValue("keys",Rows[i+4],(long)home.Bindings[i]).AsInt64();
        for(int i=0;i<6;i++) away.Bindings[i]=(Key)prefs.GetValue("away",Rows[i+4],(long)away.Bindings[i]).AsInt64();
        ApplyQuality();
    }
    void ApplyQuality(){
        var v=GetViewport();
        v.Msaa3D=quality==0?Viewport.Msaa.Disabled:quality==1?Viewport.Msaa.Msaa2X:Viewport.Msaa.Msaa4X;
        v.Scaling3DScale=quality==0?.76f:1f;
        foreach(WorldEnvironment w in FindChildren("*","WorldEnvironment",true,false))w.Environment.SsaoEnabled=quality>0;
    }
    bool Preferences(Key key){
        if(screen!=Screen.Setup && screen!=Screen.Pause)return false;
        if(key==Key.F1||options&&key==Key.Escape){
            options=!options;listening=false;overlay.QueueRedraw();return true;
        }
        if(!options)return false;
        if(!listening && key==Key.Tab)second=!second;
        else if(listening && key!=Key.None){
            int other=System.Array.IndexOf(EditKeys,key);
            if(other>=0)EditKeys[other]=EditKeys[opt-4];
            EditKeys[opt-4]=key;listening=false;
        } else if(key==Key.Up)opt=(opt+9)%10;
        else if(key==Key.Down)opt=(opt+1)%10;
        else if(key==Key.Enter&&opt>=4)listening=true;
        else if(key is Key.Left or Key.Right){
            int d=key==Key.Left?-1:1;
            float Move(float v)=>Mathf.Clamp(Mathf.Round(v*10+d)/10,0,1);
            if(opt==0){quality=(quality+3+d)%3;ApplyQuality();}
            if(opt==1)audio.Crowd=Move(audio.Crowd);
            if(opt==2)audio.Effects=Move(audio.Effects);
            if(opt==3)audio.Referee=Move(audio.Referee);
        }
        prefs.SetValue("mix","quality",quality);prefs.SetValue("mix","crowd",audio.Crowd);
        prefs.SetValue("mix","effects",audio.Effects);prefs.SetValue("mix","ref",audio.Referee);
        for(int i=0;i<6;i++)prefs.SetValue("keys",Rows[i+4],(long)home.Bindings[i]);
        for(int i=0;i<6;i++)prefs.SetValue("away",Rows[i+4],(long)away.Bindings[i]);
        prefs.Save(SettingsPath);overlay.QueueRedraw();return true;
    }
    void SettingsPanel(){
        Rect(0,0,1600,900,new Color("061328dd"));Card(406,65,788,770,Glass,22);
        Txt("MATCH SETTINGS",460,146,40,Ice,680,title);
        for(int i=0;i<10;i++){
            int y=220+i*52;
            string value=i switch{0=>quality==0?"LOW":quality==1?"MEDIUM":"HIGH",1=>$"{audio.Crowd:P0}",2=>$"{audio.Effects:P0}",3=>$"{audio.Referee:P0}",_=>listening&&i==opt?"PRESS KEY":EditKeys[i-4].ToString()};
            if(i==opt)Card(450,y-35,700,48,new Color("264572"),7);
            Txt(Rows[i],495,y,23,i==opt?Lime:Ice);
            Txt(value,890,y,22,i==opt?Lime:Ice,200);
        }
        Txt($"Tab changes side    •    Enter rebinds P{(second?2:1)}    •    Esc returns",450,773,20,Muted,700);
    }
}