using System;
using FootballSim;
public static class Balance {
 public static void Run(){
 for(int sample=0;sample<=4;sample++){
 int n=sample==0?100:25,zero=0,pen=0,shots=0,goals=0,slides=0,fouls=0,dives=0,red=0,allGoals=0,allShots=0,home=0,away=0;
 for(int i=1;i<=n;i++){
 var m=sample==0 ? new Match((uint)i,halfSeconds:180):new Match((uint)(300+i*17),(Shape)(i%3),(Shape)((i+1)%3),180,true,i%4,(i+1)%4);
 if(sample>0){m.Level[0]=sample-1;m.Level[1]=2;}
 while(m.State!=Phase.Finished && m.Tick<160000){
 var previous=m.State;
 m.Step();
 if(m.State==Phase.Shootout && previous!=Phase.Shootout)pen++;
 if(m.Period==1 && ((previous!=Phase.Interval && m.State==Phase.Interval)||m.State==Phase.Finished)){
 var a=m.Teams[0];var b=m.Teams[1];
 if(a.Goals+b.Goals==0)zero++;
 goals+=a.Goals+b.Goals;shots+=a.Shots+b.Shots;home+=a.Goals;away+=b.Goals;
 }
 if(m.State==Phase.Play)foreach(var p in m.Players)if(!p.Keeper&&p.Slide==57)slides++;
 }
 if(m.State!=Phase.Finished)throw new Exception("timeout");
 foreach(var t in m.Teams){fouls+=t.Fouls;dives+=t.Dives;allGoals+=t.Goals;allShots+=t.Shots;}
 foreach(var p in m.Players)if(p.SentOff)red++;
 }
 Console.WriteLine($"sample {sample} games {n} shots {shots} goals {goals} ({home}/{away}) zero {zero} shootouts {pen} including ET shots {allShots} goals {allGoals} slides {slides} fouls {fouls} dives {dives} red {red}");
 }
 }
}