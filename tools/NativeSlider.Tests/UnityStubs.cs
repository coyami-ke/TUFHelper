using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public class MonoBehaviour { protected object StartCoroutine(IEnumerator routine)=>null; }
    public class Sprite {}
    public class RectTransform { public Vector2 anchoredPosition; public T GetComponent<T>() where T:new()=>new(); }
    public struct Vector2
    { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 Lerp(Vector2 a,Vector2 b,float t)=>new(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t); }
    public static class Time { public static float deltaTime=.016f; }
    public static class Mathf
    { public static int Clamp(int v,int min,int max)=>v<min?min:v>max?max:v;public static int RoundToInt(float v)=>(int)MathF.Round(v);public static int Abs(int v)=>Math.Abs(v); }
    public static class RectTransformUtility
    { public static bool ScreenPointToLocalPointInRectangle(RectTransform rect,Vector2 point,object camera,out Vector2 local){local=point;return true;} }
    public class HeaderAttribute:Attribute { public HeaderAttribute(string text){} }
    public class TooltipAttribute:Attribute { public TooltipAttribute(string text){} }
}
namespace UnityEngine.UI
{ public class Image { public UnityEngine.Sprite sprite;public UnityEngine.RectTransform rectTransform=new();public T GetComponent<T>() where T:new()=>new(); } }
namespace UnityEngine.EventSystems
{
    public class PointerEventData { public UnityEngine.Vector2 position;public object pressEventCamera; }
    public interface IPointerClickHandler{}public interface IPointerDownHandler{}public interface IPointerUpHandler{}
}
namespace TUFHelper
{
    public class Settings { public int MinDiff=1,MaxDiff=3,MinQDiff=1,MaxQDiff=3; }
    public static class Main { public static object assets=new();public static Settings Setting=new();public static UnityEngine.Sprite GetSpriteFromAssets(string path)=>new(); }
}
namespace TUFHelper.Utils
{
    public static class DiffSpriteHelper
    {
        public static Dictionary<int,string> DiffIDRegister=new(){{1,"P1"},{21,"G1"},{41,"U1"},{56,"Q1"},{57,"Q2"},{58,"Q3"}};
        public static bool IsSpecialDiff(string value)=>value.StartsWith("Q");
        public static bool IsQuantumDiff(string value)=>value.StartsWith("Q");
        public static string GetSpriteFromId(int value)=>"DiffIcons/"+DiffIDRegister[value]+".png";
        public static string[] GetQuantumDiffs()=>new[]{"Q1","Q2","Q3"};
    }
}
