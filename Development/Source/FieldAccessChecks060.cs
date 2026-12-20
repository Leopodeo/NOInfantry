using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Disposable selftest only. Exercise the same Mono runtime as the game.
    internal static class FieldAccessChecks060
    {
        private class Parent { private int inherited=7; public int Hidden=9; public int ReadInherited()=>inherited; }
        private sealed class Data:Parent
        {
            public float Scalar=1.25f;public Vector3 Point=new Vector3(1,2,3);public string Text="old";
            public object Any="text";public static int Static=4;public readonly int Readonly=12;
            public new int Hidden=11;
        }
        private struct Box { public int Number; }
        private static T OldGet<T>(object o,string name)=>(T)AccessTools.Field(o.GetType(),name).GetValue(o);
        private static void OldSet(object o,string name,object value)=>AccessTools.Field(o.GetType(),name).SetValue(o,value);
        private static void Check(bool v,string text){if(!v)throw new Exception("Field cache: "+text);}
        private static Type Error(Action action){try{action();return null;}catch(Exception ex){return ex.GetType();}}
        private static double Measure(Action action){var timer=Stopwatch.StartNew();action();timer.Stop();return timer.Elapsed.TotalMilliseconds;}
        internal static void Run()
        {
            var d=new Data();Check(F.Get<float>(d,"Scalar")==OldGet<float>(d,"Scalar"),"float read");
            Check(F.Get<Vector3>(d,"Point")==OldGet<Vector3>(d,"Point"),"struct read");
            F.Set(d,"Scalar",2.5f);F.Set(d,"Point",new Vector3(4,5,6));F.Set(d,"inherited",8);
            Check(d.Scalar==2.5f&&d.Point==new Vector3(4,5,6)&&d.ReadInherited()==8,"typed writes/private base");
            Check(F.Get<int>(d,"Hidden")==11&&F.Get<int>(d,"Static")==4,"hiding/static read");
            F.Set(d,"Static",13);Check(Data.Static==13,"static write");
            F.Set(d,"Text",null);Check(d.Text==null,"null literal");F.Set(d,"Text",(object)"new");
            Check(F.Get<string>(d,"Any")=="text"&&F.Get<object>(d,"Scalar").Equals(2.5f)&&d.Text=="new","reference casts/boxing/dynamic set");
            F.Set(d,"Scalar",5);Check(d.Scalar==5,"reflection numeric binder preserved");
            object boxed=new Box{Number=2};F.Set(boxed,"Number",6);Check(((Box)boxed).Number==6,"boxed struct writer");
            var a=new Data();var b=new Data();
            Check(Error(()=>F.Set(a,"Readonly",21))==Error(()=>OldSet(b,"Readonly",21))&&a.Readonly==b.Readonly,"readonly fallback");
            Check(Error(()=>F.Get<int>(d,"Scalar"))==Error(()=>OldGet<int>(d,"Scalar")),"invalid boxed cast");
            Check(Error(()=>F.Set(d,"Point","invalid"))==Error(()=>OldSet(d,"Point","invalid")),"invalid writer");
            Check(Error(()=>F.Get<int>(d,"missing"))==typeof(MissingFieldException),"missing field");
            Check(Error(()=>F.Get<int>(null,"missing"))==typeof(NullReferenceException),"null target");
            Parallel.For(0,2000,i=>{var data=new Data();F.Set(data,"Scalar",(float)i);if(F.Get<float>(data,"Scalar")!=i)throw new Exception("cache concurrency");});
            const int n=200000;float oldSum=0,newSum=0;
            for(int i=0;i<500;i++){F.Set(d,"Scalar",(float)i);F.Get<float>(d,"Scalar");OldGet<float>(d,"Scalar");}
            GC.Collect();double oldRead=Measure(()=>{for(int i=0;i<n;i++)oldSum+=OldGet<float>(d,"Scalar");});
            double newRead=Measure(()=>{for(int i=0;i<n;i++)newSum+=F.Get<float>(d,"Scalar");});
            double newWrite=Measure(()=>{for(int i=0;i<n;i++)F.Set(d,"Scalar",(float)i);});
            double oldWrite=Measure(()=>{for(int i=0;i<n;i++)OldSet(d,"Scalar",(float)i);});
            Check(oldSum==newSum,"benchmark read result");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"fields060.txt"),
                "PASS: field/cache semantic compatibility and concurrent calls in Unity Mono.\n"+
                $"Iterations={n}; old read ms={oldRead:F3}; cached read ms={newRead:F3}; old write ms={oldWrite:F3}; cached write ms={newWrite:F3}\n"+
                "Microbenchmark only; not an FPS benchmark. No timing threshold is asserted.\n");
            Plugin.Log.LogInfo(File.ReadAllText(Path.Combine(BepInEx.Paths.GameRootPath,"fields060.txt")));
        }
    }
}
