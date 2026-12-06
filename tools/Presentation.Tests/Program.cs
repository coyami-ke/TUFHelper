using System;
using System.Linq;
using TUFHelper.Multiplayer;

static class Program
{
    static int checks;
    static void Check(bool pass,string label) { if(!pass)throw new Exception(label);checks++;Console.WriteLine("PASS: "+label); }
    static void Main()
    {
        Check(MultiplayerDeathPulse.Scale(0)==1&&MultiplayerDeathPulse.Scale(MultiplayerDeathPulse.Duration)==1,"ported death pulse begins and ends at the original scale");
        Check(Math.Abs(MultiplayerDeathPulse.Scale(MultiplayerDeathPulse.Duration*.38f)-1.11f)<.00001,"TUFPlay's 38% grow phase peaks at 1.11x");
        Check(Enumerable.Range(0,1000).All(i=>{var s=MultiplayerDeathPulse.Scale(i/1000f);return s>=1&&s<=1.11001f;}),"pulse cannot overshoot or leave a permanently enlarged icon");
        Check(MultiplayerDeathPulse.Fade(0)==0&&MultiplayerDeathPulse.Fade(.2778f)==1,"TUFPlay's red flash settles after 0.2778 seconds");
        var round=Guid.NewGuid().ToString("N");var all=Enumerable.Range(1,40).Select(i=>new MultiplayerLiveMetric{Player=(ulong)i,Sequence=i,Accuracy=98.765f,Misses=i}).ToArray();
        var bytes=MultiplayerLiveMetrics.Encode(round,all);
        Check(bytes.Length==984&&MultiplayerLiveMetrics.Decode(bytes,out var decodedRound,out var decoded)&&decodedRound==round&&decoded.Count==40&&decoded[39].Sequence==40,"40-player live batches roundtrip below the Steam unreliable-packet size");
        Check(!MultiplayerLiveMetrics.Decode(bytes.Take(bytes.Length-1).ToArray(),out _,out _)&&!MultiplayerLiveMetrics.Decode(new byte[24],out _,out _),"truncated packets and incorrect format are rejected");
        foreach(var invalid in new[]{float.NaN,float.PositiveInfinity,-1f,101f})
        { var packet=MultiplayerLiveMetrics.Encode(round,new[]{new MultiplayerLiveMetric{Player=1,Sequence=1,Accuracy=invalid}});Check(!MultiplayerLiveMetrics.Decode(packet,out _,out _),"invalid live accuracy rejected: "+invalid); }
        Check(!MultiplayerLiveMetrics.Decode(MultiplayerLiveMetrics.Encode(round,new[]{new MultiplayerLiveMetric{Player=1,Sequence=1,Accuracy=99,Misses=-1}}),out _,out _),"negative live deaths are rejected");
        var content=MultiplayerTrackLayout.ContentHeight(50);
        Check(content>MultiplayerTrackLayout.ViewportHeight*10,"a 50-track page keeps the height of every loaded row, including hidden rows");
        var bottom=content-MultiplayerTrackLayout.ViewportHeight;
        Check(MultiplayerTrackLayout.Visible(49,bottom,MultiplayerTrackLayout.ViewportHeight)&&!MultiplayerTrackLayout.Visible(0,bottom,MultiplayerTrackLayout.ViewportHeight),"scrolling reaches the last track instead of stopping at the first viewport");
        Check(Enumerable.Range(0,50).Where(i=>MultiplayerTrackLayout.Visible(i,bottom,MultiplayerTrackLayout.ViewportHeight)).All(i=>i>=45),"virtualization activates the bottom rows without bringing the first page back");
        Check(MultiplayerTrackLayout.ContentHeight(100)>content&&MultiplayerTrackLayout.FirstIndex(bottom)==46,"pagination expands the content without resetting the current scroll offset");
        Check(MultiplayerTrackLayout.ContentHeight(0)==MultiplayerTrackLayout.ViewportHeight&&MultiplayerTrackLayout.FirstIndex(-20)==0,"empty and overscrolled lists have valid layout bounds");
        Check(Enumerable.Range(0,4).All(i=>Math.Abs(TUFHelper.Presentation.FrontMenuLayout.Y[i]-TUFHelper.Presentation.FrontMenuLayout.Height(i)/2-TUFHelper.Presentation.FrontMenuLayout.Y[i+1]-TUFHelper.Presentation.FrontMenuLayout.Height(i+1)/2)<.01f),"menu rows touch exactly so their full-height color lines form one connected column");
        Check(TUFHelper.Presentation.FrontMenuLayout.Y[0]+TUFHelper.Presentation.FrontMenuLayout.Height(0)/2==230&&TUFHelper.Presentation.FrontMenuLayout.Y[4]-TUFHelper.Presentation.FrontMenuLayout.Height(4)/2==-230,"compact menu is centered within a 460px height and clear of the footer and profile");
        Check(Enumerable.Range(0,4).All(i=>Math.Abs(TUFHelper.Presentation.FrontMenuLayout.EdgeX(i,-TUFHelper.Presentation.FrontMenuLayout.Height(i)/2)-TUFHelper.Presentation.FrontMenuLayout.EdgeX(i+1,TUFHelper.Presentation.FrontMenuLayout.Height(i+1)/2))<.001f),"adjacent parallelograms share the same left and right endpoints without broken accent lines");
        Check(Enumerable.Range(0,5).All(i=>TUFHelper.Presentation.FrontMenuLayout.Contains(i,0,0)&&!TUFHelper.Presentation.FrontMenuLayout.Contains(i,0,TUFHelper.Presentation.FrontMenuLayout.Height(i)/2+1)),"every menu has a stable pointer target without claiming a neighboring row");
        var halfWidth=TUFHelper.Presentation.FrontMenuLayout.Width/2;
        var nearTop=TUFHelper.Presentation.FrontMenuLayout.Height(0)/2-1;
        Check(!TUFHelper.Presentation.FrontMenuLayout.Contains(0,-halfWidth+1,nearTop)&&TUFHelper.Presentation.FrontMenuLayout.Contains(0,halfWidth+nearTop*TUFHelper.Presentation.FrontMenuLayout.Slant-1,nearTop),"slanted cutouts reject clicks and protruding corners remain clickable");
        Console.WriteLine(checks+" gameplay presentation checks passed.");
    }
}
