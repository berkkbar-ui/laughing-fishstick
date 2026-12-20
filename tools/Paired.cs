using System;
namespace FootballSim {
public static class Paired {
 public static void Run(int first,int count){
 int goals=0,shots=0,nil=0,attempts=0,complete=0,slides=0;
 for(int seed=first;seed<first+count;seed++){
 var m=new Match((uint)seed,halfSeconds:180);
 m.Level[0]=m.Level[1]=2;
 while(m.State!=Phase.Finished && m.Period<2 && m.Tick<150000){
 m.Step();
 foreach(var p in m.Players)if(!p.Keeper && p.Slide==57)slides++;
 if(m.Period==1 && m.State==Phase.Interval)break;
 }
 if(m.Tick>=150000)throw new Exception("timeout "+seed);
 if(m.Teams[0].Goals+m.Teams[1].Goals==0)nil++;
 foreach(var s in m.Teams){goals+=s.Goals;shots+=s.Shots;attempts+=s.Attempts;complete+=s.Completed;}
 }
 Console.WriteLine($"First {first}, n {count}, goals {goals}, shots {shots}, scoreless {nil}, passing {complete}/{attempts}, slides {slides}");
 }
}}
