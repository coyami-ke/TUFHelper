using System;
using TUFHelper.Multiplayer;
using UnityEngine;
using UnityEngine.UI;

static class Program
{
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;Console.WriteLine("PASS: "+label);}
    static T Cold<T>() where T:DiffSlider,new()=>new(){minDiffImage=new Image(),maxDiffImage=new Image(),targetRectTransform=new RectTransform()};
    static void Main()
    {
        var cold=Cold<DiffSliderQuantum>();var observed=false;
        try{cold.SelectedMaxDiff=0;}catch(NullReferenceException){observed=true;}
        Check(observed,"actual native slider source reproduces the logged setter crash before Start");
        Check(MultiplayerSliderLifecycle.EnsureReady(cold)&&cold.CountDiffs()==3,"inactive Q slider initializes its native handle references before borrowing");
        cold.SelectedMinDiff=1;cold.SelectedMaxDiff=2;
        Check(MultiplayerSliderLifecycle.EnsureReady(cold)&&cold.SelectedMinDiff==1,"repeated readiness checks preserve the host's selected range");
        Check(!MultiplayerSliderLifecycle.RunNativeStart(cold,true),"deferred Unity Start cannot reset an already borrowed Q range");
        Check(MultiplayerSliderLifecycle.RunNativeStart(cold,false),"ordinary Play keeps its original Unity Start behavior");
        var pgu=Cold<DiffSliderPGU>();
        Check(MultiplayerSliderLifecycle.EnsureReady(pgu)&&pgu.CountDiffs()==3,"inactive PGU range uses the actual upstream initializer too");
        pgu.minSliderPositionX=-pgu.MaxWidth/2;pgu.SelectedMaxDiff=0;pgu.Init(pgu.diffPairs);pgu.SelectedMinDiff=1;pgu.SelectedMaxDiff=2;
        Check(pgu.SelectedMinDiff==1&&pgu.SelectedMaxDiff==2,"layout remount safely resets and reapplies both initialized handles");
        Check(!MultiplayerSliderLifecycle.EnsureReady(null)&&!MultiplayerSliderLifecycle.EnsureReady(new DiffSliderQuantum()),"incomplete scene controls defer mounting instead of throwing");
        Console.WriteLine(checks+" native slider lifecycle checks passed.");
    }
}
