"""Exercise the production town clock without a Unity license (fake transport and engine time).

Run: python Tools/test_no_curfew_clock.py
This checks clock arithmetic, host/client rollover, sleep-message races and restoring a
visitor's own time. It does not replace the rendered solo and LAN gameplay audits.
"""
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "LocalToolData" / "NoCurfewClock"


def method(source, signature):
    start = source.index(signature)
    brace = source.index("{", start)
    depth = 1
    end = brace + 1
    while depth:
        depth += (source[end] == "{") - (source[end] == "}")
        end += 1
    return source[start:end]


STUBS = r'''
using System;
using System.Globalization;
namespace UnityEngine {
    public class Object { public static implicit operator bool(Object o) => o != null; }
    public static class Mathf {
        public static float Min(float a,float b) => Math.Min(a,b);
        public static float Max(float a,float b) => Math.Max(a,b);
        public static int Max(int a,int b) => Math.Max(a,b);
        public static int FloorToInt(float a) => (int)Math.Floor(a);
        public static float Abs(float a) => Math.Abs(a);
    }
    public static class Time { public static float unscaledTime; }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) {}
    }
}
namespace Unity.Netcode {
    public interface INetworkSerializeByMemcpy {}
    public enum NetworkVariableReadPermission { Everyone }
    public enum NetworkVariableWritePermission { Server }
    public class NetworkVariable<T> {
        public T Value;
        public NetworkVariable(T value,NetworkVariableReadPermission r,NetworkVariableWritePermission w) { Value=value; }
    }
    public class ClockTime { public double Time; }
    public class NetworkManager { public ClockTime ServerTime = new ClockTime(); }
}
namespace SidneyHarbor.Game {
    public class SidState { public int day=1, homeDay, weather, homeWeather; public float minutes=510, homeMinutes; public string DayName=>"Day"; public string Clock=>minutes.ToString(); }
    public static class SidSave { public static SidState State=new SidState(); public static event Action<SidState> OnMigrate; }
    public class SidGame : UnityEngine.Object {
        public static SidGame I=new SidGame(); public bool Started=true; public int mornings;
        public void MorningTogether(int day,float minutes,bool slept=true) { mornings++; SidSave.State.day=day; SidSave.State.minutes=minutes; }
    }
    public class SidWorld : UnityEngine.Object {
        public static SidWorld I=new SidWorld(); public float minutesPerSecond=1;
        public static bool UsesSidneyTime => false;
        CALENDAR_MEMBERS
        public void ReplanShowers() {}
        NORMALIZE_METHOD
    }
    public static class SidOnline { public enum Link { None, Direct } public static Link Kind; }
    public class SidHUD : UnityEngine.Object { public static SidHUD I; public void Toast(string text,int color,int duration) {} }
    public static class SidUI { public const int Sea=0; }
    public partial class SidNetPlayer : UnityEngine.Object {
        public static SidNetPlayer Local, Host; public bool IsServer;
        public Unity.Netcode.NetworkManager NetworkManager=new Unity.Netcode.NetworkManager();
        public static void Reset(bool host) {
            synced=false; wroteDay=-1; wroteMinutes=-1; aheadSince=-1;
            SidSave.State=new SidState(); SidGame.I=new SidGame(); SidWorld.I=new SidWorld();
            SidOnline.Kind=SidOnline.Link.Direct;
            Local=new SidNetPlayer { IsServer=host }; Host=host ? Local : new SidNetPlayer { IsServer=true };
            UnityEngine.Time.unscaledTime=0;
        }
        public static void Mark(int day,float minutes,double now=0) {
            Local.NetworkManager.ServerTime.Time=now;
            Host.townClock.Value=new TownClock { day=day,minutes=minutes,at=now };
        }
    }
}
class Program {
    static int checks;
    static void Check(bool ok,string text) { if(!ok) throw new Exception(text); checks++; Console.WriteLine("PASS "+text); }
    static void Clock(double now) {
        SidneyHarbor.Game.SidNetPlayer.Local.NetworkManager.ServerTime.Time=now;
        SidneyHarbor.Game.SidNetPlayer.FollowTownClock();
    }
    static void Main() {
        using_alias_placeholder
    }
}
'''

CHECKS = r'''
        CultureInfo.CurrentCulture = new CultureInfo("es-MX");
        int december8 = 100003 + (new DateTime(2026,12,8) - new DateTime(1970,1,5)).Days;
        Check(SidWorld.CalendarDate(december8) == "Tuesday, December 8", "calendar weekday and month stay English on a Spanish system");
        Check(SidWorld.CalendarDate(1) == null, "simulated days keep their own display");
        foreach (float minutes in new[] { 1439.9f,1440f,1530f,1560f,1800f,1859.9f }) {
            int day=4; float m=minutes;
            SidWorld.NormalizeClock(ref day,ref m);
            Check(day==4 && m==minutes,"night remains continuous at minute "+minutes);
        }
        { int day=4; float m=1860.25f; SidWorld.NormalizeClock(ref day,ref m);
          Check(day==5 && m==420.25f,"dawn rolls once and retains fractional time"); }
        { int day=4; float m=4740; SidWorld.NormalizeClock(ref day,ref m);
          Check(day==7 && m==420,"multiple elapsed days normalize correctly"); }
        foreach (bool host in new[] { true,false }) {
            SidNetPlayer.Reset(host);
            if (!host) SidNetPlayer.Mark(5,1559);
            else { SidSave.State.day=5; SidSave.State.minutes=1559; }
            Clock(0); Clock(2);
            Check(SidSave.State.day==5 && SidSave.State.minutes==1561,"host="+host+": time advances past 2 am");
            Check(SidGame.I.mornings==0,"host="+host+": 2 am never starts a morning");
            Clock(301.5);
            Check(SidSave.State.day==6 && SidSave.State.minutes==420.5f,"host="+host+": seamless natural dawn");
            Clock(302); Clock(303);
            Check(SidGame.I.mornings==1 && SidSave.State.minutes==422,"host="+host+": dawn runs once without clock rewind");
            Clock(1742);
            Check(SidSave.State.day==7 && SidSave.State.minutes==421 && SidGame.I.mornings==2,"host="+host+": second uninterrupted night");
        }
        SidNetPlayer.Reset(false); SidNetPlayer.Mark(10,1859); Clock(0); Clock(2);
        Check(SidSave.State.homeDay==1 && SidSave.State.homeMinutes==510,"visitor retains its own clock through natural dawn");
        SidOnline.Kind=SidOnline.Link.None; SidNetPlayer.FollowTownClock();
        Check(SidSave.State.day==1 && SidSave.State.minutes==510 && SidSave.State.homeDay==0,"leaving restores the visitor's own day and time");
        SidNetPlayer.Reset(false); SidNetPlayer.Mark(2,1500); Clock(0);
        SidGame.I.MorningTogether(3,420); Clock(1);
        Check(SidSave.State.day==3 && SidSave.State.minutes==420,"early voluntary morning RPC survives an old clock mark");
        SidNetPlayer.Mark(3,420,2); Clock(3);
        Check(SidSave.State.day==3 && SidSave.State.minutes==421 && SidGame.I.mornings==1,"new voluntary sleep mark resumes without a duplicate morning");
        SidNetPlayer.Reset(false); SidNetPlayer.Mark(8,1861); Clock(0);
        Check(SidSave.State.day==9 && SidSave.State.minutes==421,"late joiner receives normalized day and time");
        SidNetPlayer.Local=new SidNetPlayer { IsServer=true }; SidNetPlayer.Host=SidNetPlayer.Local;
        Clock(20); Clock(21);
        Check(SidSave.State.day==9 && SidSave.State.minutes==422,"host migration resumes the normalized clock");
        SidSave.State.day=10; SidSave.State.minutes=480; Clock(22); Clock(23);
        Check(SidSave.State.day==10 && SidSave.State.minutes==481,"host voluntary sleep re-marks a clock after natural dawn");
        Console.WriteLine("RESULT PASS ("+checks+" checks)");
'''


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    dotnet = Path(shutil.which("dotnet"))
    base = dotnet.parent
    compiler = sorted((base / "sdk").glob("*/Roslyn/bincore/csc.dll"))[-1]
    refs = sorted((base / "packs/Microsoft.NETCore.App.Ref").glob("*/ref/*"))[-1]
    version = refs.parent.parent.name
    world = (ROOT / "Assets/Sidney/Scripts/Game/SidWorld.cs").read_text(encoding="utf-8")
    source = STUBS.replace("NORMALIZE_METHOD", method(world, "public static void NormalizeClock"))
    calendar = world[world.index("static readonly DateTime CalendarEpoch"):world.index("internal void SyncSidneyClock")]
    source = source.replace("CALENDAR_MEMBERS", calendar)
    source = source.replace("using_alias_placeholder", CHECKS)
    source = "using SidneyHarbor.Game;\nusing UnityEngine;\n" + source
    (OUT / "Program.cs").write_text(source, encoding="utf-8")
    clock = ROOT / "Assets/Sidney/Scripts/Game/Online/SidNetPlayerClock.cs"
    args = ["-nologo", "-target:exe", f'-out:"{OUT / "ClockTests.dll"}"', "-nowarn:0067,0649"]
    args += [f'-r:"{ref}"' for ref in refs.glob("*.dll")]
    args += [f'"{OUT / "Program.cs"}"', f'"{clock}"']
    rsp = OUT / "compile.rsp"
    rsp.write_text("\n".join(args), encoding="utf-8")
    subprocess.run([str(dotnet), str(compiler), "@" + str(rsp)], check=True)
    (OUT / "ClockTests.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": refs.name, "framework": {"name": "Microsoft.NETCore.App", "version": version}
    }}), encoding="utf-8")
    result = subprocess.run([str(dotnet), str(OUT / "ClockTests.dll")], capture_output=True, text=True)
    print(result.stdout, end="")
    print(result.stderr, end="")
    report = ROOT / "Reports/Sidney/NoCurfew/clock-tests.txt"
    report.parent.mkdir(parents=True, exist_ok=True)
    report.write_text(result.stdout + result.stderr, encoding="utf-8")
    result.check_returncode()


if __name__ == "__main__":
    main()
