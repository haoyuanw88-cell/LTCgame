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
    .Where(method => method.Name.StartsWith("Verify") && method.Name != "VerifyAfterScriptReload").ToArray();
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
float Metric(CognitiveGameResult value, string key) => value.metrics.Single(metric => metric.key == key).value;

var stroop = Score("stroop_color_match", Enumerable.Range(1, 12).Select(i => i <= 6
    ? Trial(i, TrialOutcome.Correct, 600, condition: "low_conflict")
    : Trial(i, TrialOutcome.Incorrect, 900, condition: "high_conflict")).ToArray());
Check("STP no correct high-conflict observations uses fallback", stroop.primaryOutcome, -250);
Check("STP missing high median encoded as zero", Metric(stroop, "high_interference_median_rt"), 0);
Check("STP missing high median encoded as zero ratio", Metric(stroop, "interference_ratio"), 0);
Check("STP still trend eligible", stroop.eligibleForTrend ? 1 : 0, 1);

var ord = Score("number_order", Trial(1, TrialOutcome.Correct, 5000, "round_summary"),
    Trial(2, TrialOutcome.Correct, 8000, "round_summary"), Trial(3, TrialOutcome.Omitted, 9000, "round_summary"));
Check("ORD sum of completed times", ord.primaryOutcome, 13000);
Check("ORD generic completion uses answered rounds", Metric(ord, "completion_rate"), 200d / 3);
var none = Score("number_order", Enumerable.Range(1, 3)
    .Select(i => Trial(i, TrialOutcome.Omitted, 9000, "round_summary")).ToArray());
Check("ORD no completed paths reports zero completion time", none.primaryOutcome, 0);

var sum = Score("number_sum", Trial(1, TrialOutcome.Correct, 4000, "round_summary"),
    Trial(2, TrialOutcome.Incorrect, 6000, "round_summary"), Trial(3, TrialOutcome.Omitted, 8000, "round_summary"));
Check("SUM answered round completion metric", Metric(sum, "completion_rate"), 200d / 3);
Check("SUM actual round completion metric", Metric(sum, "planning_round_completion_rate"), 100d / 3);
Check("SUM display index rounds completed", sum.performanceScore, 33.3);

foreach (var game in new[] { "pipe_connection", "supermarket_shopping" }) {
    Check($"{game} faster completion task index", Score(game, Trial(1, TrialOutcome.Correct, 12000, "round_summary")).performanceScore, 100);
    Check($"{game} slower completion task index", Score(game, Trial(1, TrialOutcome.Correct, 90000, "round_summary")).performanceScore, 100);
}
var card = Score("card_memory_battle", Trial(1, TrialOutcome.Correct, 1200), Trial(2, TrialOutcome.Incorrect, 1400),
    Trial(3, TrialOutcome.Correct, 1600), Trial(4, TrialOutcome.Incorrect, 1000, "summary"));
Check("CRD excludes battle summary from pair accuracy", card.performanceScore, 66.7);

var gopher = Score("gopher_reaction", Trial(1, TrialOutcome.Correct, 500), Trial(2, TrialOutcome.Incorrect, 600),
    Trial(3, TrialOutcome.Correct, 750), Trial(4, TrialOutcome.Omitted, 1500), Trial(5, TrialOutcome.Omitted, 1500));
Check("GOP hit rate among actions", gopher.accuracy * 100, 200d / 3);
Check("GOP task index includes omissions", gopher.performanceScore, 40);

var quiz = Enumerable.Range(1, 10).Select(i => Trial(i, i <= 8 ? TrialOutcome.Correct : TrialOutcome.Incorrect, 3000)).ToArray();
quiz[0].exclusionReason = "assistant_hint_shown";
quiz[1].exclusionReason = "assistant_hint_shown";
Check("QIZ game result counts hinted answers", quiz.Count(t => t.outcome == TrialOutcome.Correct), 8);
Check("QIZ task index excludes hinted answers", Score("true_false_life_quiz", quiz).performanceScore, 75);

var rush = new LTCChallengeRun(7);
for (int i = 0; i < rush.EnemyMaxHealth - 1; i++) rush.Resolve(true);
float multiplier = rush.Multiplier;
rush.Resolve(true);
Check("RUSH kill award with pre-increment multiplier", rush.LastAward, (int)(150 * multiplier));
rush.SpawnEnemy();
rush.Resolve(false);
Check("RUSH failure resets multiplier", rush.Multiplier, 1);

Check("All-games mean day 1, same selected-game result", new[] { 60, 60 }.Average(), 60);
Check("All-games mean day 2, adds unrelated 100-point completion", new[] { 60, 100 }.Average(), 80);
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
