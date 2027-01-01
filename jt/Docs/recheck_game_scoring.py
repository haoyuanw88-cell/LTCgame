"""Run synthetic scoring checks against the checked-in C# with .NET 10."""

from pathlib import Path
from shutil import copyfile
from subprocess import run
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[1]
ASSESSMENT = ROOT / "Assets/new LTC/認知評估"

# The selected production classes use only these Unity helpers in the checked paths.
UNITY_HELPERS = """
namespace UnityEngine {
    public static class Mathf {
        public static float Abs(float x) => System.MathF.Abs(x);
        public static float Round(float x) => System.MathF.Round(x);
        public static int Max(int x, int y) => System.Math.Max(x, y);
        public static bool Approximately(float x, float y) =>
            System.MathF.Abs(x - y) < System.MathF.Max(1e-6f *
            System.MathF.Max(System.MathF.Abs(x), System.MathF.Abs(y)), float.Epsilon * 8f);
    }
    public static class Debug {
        public static void Log(object value) => System.Console.WriteLine(value);
        public static void LogError(object value) => throw new System.Exception(value.ToString());
    }
}
namespace UnityEditor {
    public sealed class InitializeOnLoadMethodAttribute : System.Attribute { }
}
"""

CHECKS = """
using System;
using System.Linq;
using System.Reflection;
using LTCCognitiveAssessment;

var existing = typeof(CognitiveScoringScientificValidityChecks).GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
    .Where(method => method.Name.StartsWith("Verify") && method.Name != "VerifyAfterScriptReload" && method.Name != "VerifyBatch").ToArray();
foreach (var method in existing) {
    method.Invoke(null, null);
    Console.WriteLine($"PASS existing: {method.Name}");
}

CognitiveTrialRecord Trial(int index, TrialOutcome outcome, long ms, string kind = "response", string condition = "") =>
    new() { trialIndex = index, eventKind = kind, condition = condition, outcome = outcome,
        reactionTimeMs = ms, roundElapsedMs = ms, frameRate = 60f };
CognitiveGameResult Score(string game, params CognitiveTrialRecord[] rows) =>
    CognitiveScoring.BuildGameResult(new CognitiveAssessmentSession { gameId = game, completed = true,
        startedAtUnixMs = 1_000_000, endedAtUnixMs = 1_060_000, taskVersion = CognitiveProtocolRegistry.ProtocolVersion,
        trials = rows.ToList() }, CognitiveDomain.WorkingMemory, -250f, 0f);
void Check(string label, double actual, double expected) {
    if (Math.Abs(actual - expected) > .001 || !double.IsFinite(actual))
        throw new Exception($"{label}: expected {expected}, got {actual}");
    Console.WriteLine(FormattableString.Invariant($"PASS observation: {label} = {actual:F3}"));
}

var stroop = Score("stroop_color_match", Enumerable.Range(1, 12).Select(i => i <= 6
    ? Trial(i, TrialOutcome.Correct, 600, condition: "low_conflict")
    : Trial(i, TrialOutcome.Incorrect, 900, condition: "high_conflict")).ToArray());
Check("STP no fallback",stroop.metrics.Count(m=>m.key=="stroop_rt_interference" || m.key=="interference_ratio"),0);
Check("STP accuracy plus speed and stability",stroop.performanceScore,70);
var rounds = Enumerable.Range(1,3).Select(i=>Trial(i,TrialOutcome.Correct,4200,"round_summary")).ToArray();
var clicks = Enumerable.Range(1,12).Select(i=>Trial(10+i,i<=10?TrialOutcome.Correct:TrialOutcome.Incorrect,300)).ToArray();
for(int i=0;i<3;i++){rounds[i].stimulusCount=i==0?4:3;rounds[i].roundIndex=i;}
for(int i=0;i<12;i++) clicks[i].roundIndex=i%3;
Check("ORD 10 of 12; 1260ms per target",Score("number_order",rounds.Concat(clicks).ToArray()).performanceScore,87.4);
Check("ORD missing completion",Score("number_order",Trial(1,TrialOutcome.Omitted,9000,"round_summary")).hasScore?1:0,0);
foreach(var t in rounds){t.minimumActionCount=2;t.actionCount=2;t.reactionTimeMs=t.roundElapsedMs=2000;}
rounds[0].actionCount=4;
Check("SUM efficiency",Score("number_sum",rounds).performanceScore,94.2);
var pipe=Trial(1,TrialOutcome.Correct,40000,"round_summary");
pipe.minimumActionCount=10;pipe.actionCount=15;
Check("PIP 15 vs 10",Score("pipe_connection",pipe).performanceScore,82.7);
pipe.minimumActionCount=-1;
Check("PIP no known optimum",Score("pipe_connection",pipe).hasScore?1:0,0);
var shop=Trial(1,TrialOutcome.Correct,15000,"round_summary");
shop.actionCount=7;shop.errorCount=2;shop.stimulusCount=5;
Check("SUP two wrong purchases",Score("supermarket_shopping",shop).performanceScore,87.1);
var pairs=Enumerable.Range(1,3).Select(i=>Trial(i,i==1?TrialOutcome.Incorrect:TrialOutcome.Correct,1000)).ToArray();
foreach(var t in pairs)t.difficulty=4;
Check("CRD unknown pair opportunity",Score("card_memory_battle",pairs).hasScore?1:0,0);
pairs[1].knownPair=true;
Check("CRD known pair recall",Score("card_memory_battle",pairs).performanceScore,86.7);
var events=Enumerable.Range(1,5).Select(i=>Trial(i,i<=2?TrialOutcome.Correct:i==3?TrialOutcome.Incorrect:TrialOutcome.Omitted,250)).ToArray();
events[2].errorType="bomb_hit";events[3].errorType="bomb_avoided";events[4].errorType="missed_visible_mole";
Check("GOP targets shots latency inhibition",Score("gopher_reaction",events).performanceScore,70.8);
var quiz=Enumerable.Range(1,10).Select(i=>Trial(i,i<=8?TrialOutcome.Correct:TrialOutcome.Incorrect,3000)).ToArray();
quiz[0].usedHint=quiz[1].usedHint=true;
Check("QIZ assisted",Score("true_false_life_quiz",quiz).performanceScore,78);

CognitiveAssessmentSession Session(int id,float score,int level=1)=>new(){
    gameId="number_order",sessionId=id.ToString(),anonymousUserId="test",completed=true,endedAtUnixMs=id,
    taskVersion="5.0.0",result=new(){hasScore=true,eligibleForTrend=true,scoringVersion="5.0.0",level=level,performanceScore=score}};
var rows=new[]{Session(1,65),Session(2,90),Session(3,70)};
Check("radar two insufficient",CognitiveScoring.BuildProfile("test",rows.Take(2).ToList()).domains.Count,0);
Check("radar median",CognitiveScoring.BuildProfile("test",rows.ToList()).domains.Single().score,70);
Check("new level",V5Score.Comparable(rows.Append(Session(4,99,2)),"number_order").Count(),1);
Check("first 65",V5Score.Reward(rows[0],Array.Empty<CognitiveAssessmentSession>()),10);
Check("record 90",V5Score.Reward(rows[1],rows.Take(1)),18);
Check("record daily cap",V5Score.Reward(Session(5,100),rows),13);
Check("duplicate",V5Score.Reward(rows[2],rows),0);
foreach(var threshold in new[]{(59.9f,8),(60f,10),(69.9f,10),(70f,12),(80f,14),(89.9f,14),(90f,16),(100f,16)})
    Check($"first score {threshold.Item1}",V5Score.Reward(Session(9,threshold.Item1),Array.Empty<CognitiveAssessmentSession>()),threshold.Item2);
var another=Session(20,95);another.anonymousUserId="other";
Check("other account neither bonus nor prior",V5Score.Reward(another,rows),16);
var old=Session(60,100);old.result.scoringVersion="4.0.0";old.taskVersion="4.0.0";
Check("exclude old version",V5Score.Comparable(rows.Append(old),"number_order").Count(),3);
Check("Taipei tomorrow",V5Score.Reward(Session(57600000,50),rows),8);
var monday=new DateTime(2026,12,28);
var weekRows=new[]{Session(1,80),Session(2,80),Session(3,80),Session(4,80),Session(5,80,2),Session(6,80)};
for(int i=0;i<weekRows.Length;i++){
    weekRows[i].endedAtUnixMs=new DateTimeOffset(monday,TimeSpan.FromHours(8)).ToUnixTimeMilliseconds()+i-1;
    weekRows[i].result.arcadePoints=new[]{990,10,20,20,900,40}[i];
}
weekRows[5].result.eligibleForTrend=false;
Check("weekly Monday bounds level quality",V5Score.Week(weekRows,"number_order",1,monday).Count,3);
Check("weekly tie high",V5Score.Week(weekRows,"number_order",1,monday)[1],20);
foreach(var x in weekRows)x.gameId="pipe_connection";
Check("weekly fewest steps",V5Score.Week(weekRows,"pipe_connection",1,monday)[0],10);
foreach(var x in weekRows)x.gameId="card_memory_battle";
weekRows[1].result.arcadePoints=-1;
Check("weekly victories only",V5Score.Week(weekRows,"card_memory_battle",1,monday)[0],20);
pairs[2].roundIndex=2;
Check("CRD counts two boards",Score("card_memory_battle",pairs).performanceScore,79.2);
Check("radar excludes shopping",CognitiveScoring.BuildProfile("test",rows.Select(x=>{x.gameId="supermarket_shopping";return x;}).ToList()).domains.Count,0);
Check("pipe one turn",PipeMinimum.Solve(new[]{17,10,36},3),1);
Check("pipe locked",PipeMinimum.Solve(new[]{17,74,36},3),-1);
Check("pipe wrong colour",PipeMinimum.Solve(new[]{17,10,164},3),-1);
var expectedMin=new[]{0,7,4,4,2,3,3,3,2,7,8,6,6,11,10,8};
foreach(var line in System.IO.File.ReadLines("levels.txt")){
    var a=line.Split(' ').Select(int.Parse).ToArray();
    int min=PipeMinimum.Solve(a.Skip(2).ToArray(),a[1]);
    Check($"Pipe {a[0]} minimum",min,expectedMin[a[0]]);
    if(min<=0)throw new Exception("Missing optimum");
}
var rush = new LTCChallengeRun(7);
for (int i = 0; i < rush.EnemyMaxHealth - 1; i++) rush.Resolve(true);
float multiplier = rush.Multiplier;
rush.Resolve(true);
Check("RUSH kill award with pre-increment multiplier", rush.LastAward, (int)(150 * multiplier));
rush.SpawnEnemy();
rush.Resolve(false);
Check("RUSH failure resets multiplier", rush.Multiplier, 1);

"""


def main():
    source = (ASSESSMENT / "CognitiveAssessmentService.cs").read_text(encoding="utf-8-sig")
    protocol_start = source.index("    public sealed class CognitiveAssessmentProtocol")
    service_start = source.index("    public static class CognitiveAssessmentService")
    scoring_start = source.index("    public static class CognitiveScoring")
    scoring = ("using System;\nusing System.Collections.Generic;\nusing System.Linq;\nusing UnityEngine;\n"
               "namespace LTCCognitiveAssessment {\n" + source[protocol_start:service_start] + source[scoring_start:])

    with TemporaryDirectory(prefix="ltc-scoring-") as temporary:
        work = Path(temporary)
        pipe = (ROOT / "Assets/FreeNet/PipeManager.cs").read_text(encoding="utf-8-sig")
        (work / "Pipe.cs").write_text(pipe[pipe.index("public static class PipeMinimum"):], encoding="utf-8")
        import re
        layouts = []
        for idx in range(1,16):
            asset = next((ROOT/"Assets").rglob(f"PipeLevel{idx}.asset")).read_text(encoding="utf-8-sig")
            parts = asset.split("  - displayName:")
            def prop(part,key):
                return re.search(r"^ +"+key+r": (.+)$",part,re.M)[1]
            h = int(prop(parts[0],"height"))
            tiles = [0]*(h*int(prop(parts[0],"width")))
            for piece in parts[1:]:
                x,y = (int(prop(piece,key)) for key in ("x","y"))
                mask = sum(v<<i for i,v in enumerate(bytes.fromhex(prop(piece,"openings"))))
                flags = sum(int(prop(piece,key))<<(4+i) for i,key in enumerate(("isStartingPipe","isEndingPipe","isRotationLocked")))
                tiles[x*h+y] = mask | flags | (128 if prop(piece,"pipeColor")=="2" else 0)
            layouts.append(" ".join(map(str,[idx,h]+tiles)))
        (work/"levels.txt").write_text(chr(10).join(layouts))
        (work / "Scoring.cs").write_text(scoring, encoding="utf-8")
        (work / "UnityHelpers.cs").write_text(UNITY_HELPERS, encoding="utf-8")
        (work / "Program.cs").write_text(CHECKS, encoding="utf-8")
        copyfile(ASSESSMENT / "CognitiveAssessmentModels.cs", work / "Models.cs")
        copyfile(ASSESSMENT / "Editor/CognitiveScoringScientificValidityChecks.cs", work / "ExistingChecks.cs")
        copyfile(ROOT / "Assets/Scripts/Challenge/LTCChallengeRun.cs", work / "ChallengeRun.cs")
        (work / "Audit.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>', encoding="utf-8")
        (work / "NuGet.Config").write_text(
            '<configuration><packageSources><clear /></packageSources></configuration>', encoding="utf-8")
        run(["dotnet", "run", "--project", str(work / "Audit.csproj")], cwd=work, check=True)


if __name__ == "__main__":
    main()
