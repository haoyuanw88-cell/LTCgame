using System;
using System.Collections.Generic;
using LTCCognitiveAssessment;
using UnityEditor;
using UnityEngine;

public static class CognitiveScoringScientificValidityChecks
{
    public static void VerifyBatch()
    {
        VerifyLowAccuracyIsNotTechnicalInvalidity();
        VerifyPracticeTrialsAreExcluded();
        VerifyUnbalancedConditionsAreRejected();
        VerifyPoorRoundPerformanceCanRemainValid();
        VerifyPaperAlignedPrimaryOutcomes();
        VerifyLegacyHistoryRemainsVisible();
#if UNITY_EDITOR
        // Exercise Unity serialization and the actual outbound DTO without network or wallet writes.
        var quiz = CreateSession("true_false_life_quiz");
        quiz.scoringVersion = CognitiveProtocolRegistry.ScoringVersion;
        for (int i=0;i<10;i++)
        {
            var t = Response(i+1,"true_false_life_knowledge",i<8 ? TrialOutcome.Correct : TrialOutcome.Incorrect);
            t.usedHint = i<2;
            quiz.trials.Add(t);
        }
        quiz.result = CognitiveScoring.BuildGameResult(quiz,CognitiveDomain.Language,0,1);
        var copy = JsonUtility.FromJson<CognitiveAssessmentSession>(JsonUtility.ToJson(quiz));
        Require(copy.result.hasScore && copy.trials[0].usedHint && copy.result.performanceScore==78,"V5 JSON round trip");
        var build = typeof(CognitiveApiUploader).GetMethod("BuildAssessmentJson",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        string body = (string)build.Invoke(null,new object[]{copy});
        Require(body.Contains("\"metricCode\":\"TPI\"") && body.Contains("\"calculationVersion\":\"5.0.0\""),
            "V5 upload metric or version absent");
        copy.result.eligibleForTrend=false;
        body=(string)build.Invoke(null,new object[]{copy});
        Require(!body.Contains("\"qualityFlag\":\"valid\""), "review-only game must not become valid on upload");
#endif
        Debug.Log("V5_BATCH_PASS");
    }

#if UNITY_EDITOR
    // Synthetic fixtures only. The authenticated test assigns the server reservation separately.
    public static void CheckResultScreens()
    {
        for(int g=0;g<8;g++){
            var r=new CognitiveGameResult{hasScore=true,eligibleForTrend=true,performanceScore=82.7f,coins=14};
            MeadowUI.Result(g,"過關成功　金幣 +14",r,g>=4&&g<=6?1:0,"完成　5 件|測試","錯買　2 次|測試","用時　42 秒|測試");
            var root=GameObject.Find("MeadowResult");
            Require(root && root.transform.Find("查看表現"),"missing result");
            if(g==6 && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var camera=new GameObject("Preview",typeof(Camera)).GetComponent<Camera>();
                var canvas=root.GetComponent<Canvas>();
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=5;
                camera.targetTexture=RenderTexture.GetTemporary(1366,768,24);
                var old=RenderTexture.active;
                var shot=new Texture2D(1366,768,TextureFormat.RGB24,false);
                try {
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active=camera.targetTexture;
                    shot.ReadPixels(new Rect(0,0,1366,768),0,0);
                    shot.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ltc-v5-screen.png"),shot.EncodeToPNG());
                } finally {
                    RenderTexture.active=old;
                    RenderTexture.ReleaseTemporary(camera.targetTexture);
                    UnityEngine.Object.DestroyImmediate(shot);
                    UnityEngine.Object.DestroyImmediate(camera.gameObject);
                }
            }
            root.transform.Find("查看表現").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Require(root.transform.Find("Details"),"missing details");
            UnityEngine.Object.DestroyImmediate(root);
        }
        Debug.Log("V5_UI_PASS");
    }

    public static void ExportV5()
    {
        VerifyBatch();
        CheckResultScreens();
        var build=typeof(CognitiveApiUploader).GetMethod("BuildAssessmentJson",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        var output=new List<string>();
        var mixed=new List<string>();
        string[] games={"stroop_color_match","number_order","number_sum","gopher_reaction","card_memory_battle","pipe_connection","supermarket_shopping","true_false_life_quiz"};
        CognitiveDomain[] domains={CognitiveDomain.AttentionInhibitoryControl,CognitiveDomain.ProcessingSpeedVisualSearch,CognitiveDomain.ExecutiveFunctionNumericalReasoning,CognitiveDomain.ProcessingSpeedVisualSearch,CognitiveDomain.WorkingMemory,CognitiveDomain.VisuospatialAbility,CognitiveDomain.WorkingMemory,CognitiveDomain.Language};
        foreach(bool harder in new[]{false,true})
        for(int g=0;g<games.Length;g++){
            var session=CreateSession(games[g]);
            session.sessionId=(g+1).ToString("x32");
            session.inputMethod="touch_or_mouse";
            session.scoringVersion="5.0.0";
            int count=new[]{12,3,3,5,3,1,1,10}[g];
            for(int i=1;i<=count;i++){
                var t=Response(i,i%2==0?"match_low_conflict":"mismatch_high_conflict",TrialOutcome.Correct);
                t.roundIndex=i;t.stimulusCount=3;t.difficulty=6;t.actionCount=t.minimumActionCount=3;
                if(g==1||g==2||g==5||g==6){
                    t.eventKind="round_summary";t.reactionTimeMs=t.roundElapsedMs=g>=5?15000:3000;
                }
                if(g==0){
                    t.expectedAnswer=t.userAnswer=i%2==0?"match":"mismatch";
                    t.stimulus=i%2==0?"red|red|red|red":"red|blue|red|blue";
                    if(harder){t.reactionTimeMs=1000+100*i;if(i==2){t.userAnswer="mismatch";t.outcome=TrialOutcome.Incorrect;}}
                }
                if(harder&&i==1&&(g==1||g==5||g==6)){
                    var miss=Response(1,"positive_only",TrialOutcome.Incorrect);
                    miss.roundIndex=1;miss.expectedAnswer="1";miss.userAnswer="3";
                    if(g==5){miss.eventKind="selection";miss.outcome=TrialOutcome.ValidAction;miss.actionCount=1;t.actionCount++;}
                    if(g==6){miss.stimulus="apple:3";t.actionCount++;t.errorCount++;}
                    session.trials.Add(miss);
                }
                if(g==1||g==2||g==5||g==6)for(int j=1;j<=3;j++){
                    var c=Response(i*10+j,"positive_only",TrialOutcome.Correct);
                    c.roundIndex=i;c.stepIndex=j;c.stimulusCount=3;
                    c.expectedAnswer=c.userAnswer=j.ToString();
                    if(g==2||g==5){c.eventKind="selection";c.outcome=TrialOutcome.ValidAction;}
                    if(g==2)c.expectedAnswer="6";
                    if(g==5)c.actionCount=j+(harder?1:0);
                    if(g==6){c.stimulus="apple:"+(4-j);c.userAnswer="apple";}
                    session.trials.Add(c);
                }
                if(g==1){t.stepIndex=3;t.expectedAnswer=t.stimulus="1,2,3";}
                if(g==2){
                    t.stimulus="1,2,3|target=6";t.expectedAnswer="6";
                    if(harder&&i==2){
                        t.stimulus="1,2,3,4|target=5";t.stimulusCount=4;t.expectedAnswer="5";t.minimumActionCount=2;
                        t.outcome=TrialOutcome.Incorrect;t.errorType="sum_exceeded_target";
                        for(int j=1;j<=3;j++)session.trials[session.trials.Count-j].expectedAnswer="5";
                        session.trials[session.trials.Count-1].outcome=TrialOutcome.Incorrect;
                    }
                }
                if(g==3){t.stimulus="gopher";if(harder&&i==1){t.errorType="bomb_hit";t.outcome=TrialOutcome.Incorrect;t.stimulus="bomb";}}
                if(g==3 && i==5){t.outcome=TrialOutcome.Omitted;t.errorType="bomb_avoided";t.stimulus="bomb";}
                if(g==4){t.knownPair=true;t.roundIndex=1;t.stimulus=i+"|"+i;t.expectedAnswer=t.userAnswer="same_card_id";}
                if(g==4&&harder&&i==1){t.stimulus="1|2";t.userAnswer="different_card_id";t.outcome=TrialOutcome.Incorrect;t.knownPair=false;}
                if(g==7){t.expectedAnswer="true";t.userAnswer=i<=8?"true":"false";t.usedHint=i<=2;if(i>8)t.outcome=TrialOutcome.Incorrect;}
                if(g==7&&harder&&i==1)t.reactionTimeMs=100;
                session.trials.Add(t);
            }
            if(g==4)session.trials.Add(new CognitiveTrialRecord{eventKind="summary",condition="battle_result",actionCount=3,errorCount=harder?1:0,userAnswer="defeat_enemy",expectedAnswer="defeat_enemy",outcome=TrialOutcome.Correct});
            int index=0;
            foreach(var trial in session.trials){trial.trialIndex=++index;trial.gameId=session.gameId;trial.taskVersion=session.taskVersion;trial.sessionId=session.sessionId;trial.inputMethod=session.inputMethod;}
            var result=session.result=CognitiveScoring.BuildGameResult(session,domains[g],0,1);
            Require(result.eligibleForTrend,"V5 fixture "+games[g]);
            result.level=g==5?5:g>=4&&g<=6?1:0;
            result.metrics.Add(new CognitiveMetric{key="play_points",value=harder?new[]{95,90,35,20,1,4,1,7}[g]:new[]{120,90,60,40,0,3,0,8}[g]});
            result.metrics.Add(new CognitiveMetric{key="play_level",value=result.level});
            result.coins=V5Score.Reward(session,new List<CognitiveAssessmentSession>());
            (harder?mixed:output).Add(result.coins+" "+(string)build.Invoke(null,new object[]{session}));
        }
        System.IO.File.WriteAllLines(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ltc-v5-fixtures.txt"),output);
        System.IO.File.WriteAllLines(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ltc-v5-mixed.txt"),mixed);
        Debug.Log("V5_EXPORT_PASS");
    }
#endif

    [InitializeOnLoadMethod]
    static void VerifyAfterScriptReload()
    {
        try
        {
            VerifyLowAccuracyIsNotTechnicalInvalidity();
            VerifyPracticeTrialsAreExcluded();
            VerifyUnbalancedConditionsAreRejected();
            VerifyPoorRoundPerformanceCanRemainValid();
            VerifyPaperAlignedPrimaryOutcomes();
            VerifyLegacyHistoryRemainsVisible();
            Debug.Log("[CognitiveValidity] 協定 5.0、論文式主要指標與歷史顯示規則自動檢查通過（6/6）。");
        }
        catch (Exception exception)
        {
            Debug.LogError("[CognitiveValidity] 科學規則自動檢查失敗：" + exception);
        }
    }

    static void VerifyLowAccuracyIsNotTechnicalInvalidity()
    {
        var session = CreateSession("stroop_color_match");
        for (int index = 0; index < 12; index++)
            session.trials.Add(Response(index + 1, index % 2 == 0 ? "match_low_conflict" : "mismatch_high_conflict",
                index < 4 ? TrialOutcome.Correct : TrialOutcome.Incorrect));
        var result = CognitiveScoring.BuildGameResult(session,
            CognitiveDomain.AttentionInhibitoryControl, 0f, 1f);
        Require(result.accuracy < .55f, "測試資料應為低正確率");
        Require(result.dataQualityPassed && result.eligibleForTrend, "低表現不可被誤判為技術無效");
    }

    static void VerifyPracticeTrialsAreExcluded()
    {
        var session = CreateSession("stroop_color_match");
        for (int index = 0; index < 4; index++)
        {
            var practice = Response(index + 1, index % 2 == 0 ? "match_low_conflict" : "mismatch_high_conflict",
                TrialOutcome.Incorrect);
            practice.isPractice = true;
            session.trials.Add(practice);
        }
        for (int index = 0; index < 12; index++)
            session.trials.Add(Response(index + 5, index % 2 == 0 ? "match_low_conflict" : "mismatch_high_conflict",
                TrialOutcome.Correct));
        var result = CognitiveScoring.BuildGameResult(session,
            CognitiveDomain.AttentionInhibitoryControl, 0f, 1f);
        Require(result.practiceTrialCount == 4 && result.trialCount == 12 && Mathf.Approximately(result.accuracy, 1f),
            "練習題必須保存但不得進入正式計分");
    }

    static void VerifyUnbalancedConditionsAreRejected()
    {
        var session = CreateSession("stroop_color_match");
        for (int index = 0; index < 12; index++)
            session.trials.Add(Response(index + 1, "match_low_conflict", TrialOutcome.Correct));
        var result = CognitiveScoring.BuildGameResult(session,
            CognitiveDomain.AttentionInhibitoryControl, 0f, 1f);
        Require(!result.eligibleForTrend && result.qualityFlags.Contains("unbalanced_condition_trials"),
            "條件不平衡資料不得進入個人趨勢");
    }

    static void VerifyPoorRoundPerformanceCanRemainValid()
    {
        var session = CreateSession("number_order");
        for (int index = 0; index < 3; index++)
        {
            var trial = Response(index + 1, "positive_only", TrialOutcome.Incorrect);
            trial.eventKind = "round_summary";
            trial.reactionTimeMs = 4000;
            trial.roundElapsedMs = 4000;
            session.trials.Add(trial);
        }
        var result = CognitiveScoring.BuildGameResult(session,
            CognitiveDomain.ProcessingSpeedVisualSearch, 0f, 3f);
        Require(result.dataQualityPassed && !result.hasScore && !result.eligibleForTrend,
            "零完成仍保留觀察，但缺速度時不計綜合分");
    }

    static void VerifyLegacyHistoryRemainsVisible()
    {
        var legacy = CreateSession("number_sum");
        legacy.taskVersion = "2.0.0";
        legacy.result = new CognitiveGameResult
        {
            primaryDomain = CognitiveDomain.ExecutiveFunctionNumericalReasoning,
            performanceScore = 83f,
            dataQualityPassed = false
        };

        CognitiveProfile profile = CognitiveScoring.BuildProfile("guest-test",
            new List<CognitiveAssessmentSession> { legacy });
        CognitiveScoring.RefreshLegacyResult(legacy);
        Require(profile.domains.Count == 0 && Mathf.Approximately(legacy.result.performanceScore, 83f),
            "保留歷史原始分數且不混入新版雷達");
    }

    static void VerifyPaperAlignedPrimaryOutcomes()
    {
        var stroop = CreateSession("stroop_color_match");
        for (int index = 0; index < 12; index++)
        {
            var trial = Response(index + 1, index % 2 == 0 ? "match_low_conflict" : "mismatch_high_conflict",
                TrialOutcome.Correct);
            trial.reactionTimeMs = index % 2 == 0 ? 600 : 900;
            stroop.trials.Add(trial);
        }
        var stroopResult = CognitiveScoring.BuildGameResult(stroop,
            CognitiveDomain.AttentionInhibitoryControl, 0f, 1f);
        Require(stroopResult.primaryOutcomeCode == "stroop_rt_interference" &&
                Mathf.Approximately(stroopResult.primaryOutcome, 300f), "Stroop干擾差公式錯誤");

        var planning = CreateSession("number_sum");
        for (int index = 0; index < 3; index++)
        {
            var trial = Response(index + 1, "target_sum", TrialOutcome.Correct);
            trial.eventKind = "round_summary";
            trial.reactionTimeMs = 3000;
            trial.roundElapsedMs = 3000;
            trial.minimumActionCount = 2;
            trial.actionCount = index == 2 ? 3 : 2;
            trial.errorCount = 0;
            trial.initialPlanningTimeMs = 800;
            planning.trials.Add(trial);
        }
        var planningResult = CognitiveScoring.BuildGameResult(planning,
            CognitiveDomain.ExecutiveFunctionNumericalReasoning, 0f, 3f);
        Require(planningResult.primaryOutcomeCode == "planning_optimal_solution_rate" &&
                Mathf.Abs(planningResult.primaryOutcome - 66.6667f) < .01f, "規劃最佳解率公式錯誤");
    }

    static CognitiveAssessmentSession CreateSession(string gameId)
    {
        return new CognitiveAssessmentSession
        {
            sessionId = "scientific-validity-check",
            gameId = gameId,
            taskVersion = CognitiveProtocolRegistry.ProtocolVersion,
            startedAtUnixMs = 1_000_000,
            endedAtUnixMs = 1_060_000,
            completed = true,
            trials = new List<CognitiveTrialRecord>()
        };
    }

    static CognitiveTrialRecord Response(int index, string condition, TrialOutcome outcome)
    {
        return new CognitiveTrialRecord
        {
            trialIndex = index,
            eventKind = "response",
            condition = condition,
            outcome = outcome,
            reactionTimeMs = 800,
            frameRate = 60f
        };
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
