using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LTCLocalizedText : MonoBehaviour
{
    private TMP_Text label;
    private string mandarin;
    private string taiwanese;
    private string displayed;
    private bool explicitTaiwanese;
    private bool richText;
    private bool autoSizing;
    private float fontSize;
    private float fontSizeMin;
    private float fontSizeMax;
    internal bool IsAnnotated { get; private set; }

    private static readonly Dictionary<string, string> Translations = new()
    {
        { "返回我的頁", "轉去我的頁" },
        { "返回暫停選單", "轉去暫停選單" },
        { "返回標題介面", "轉去標題畫面" },
        { "顯示遊戲教學", "顯示遊戲的玩法" },
        { "解鎖所有關卡", "解鎖逐關" },
        { "開啟", "拍開" },
        { "關閉", "關起來" },
        { "恢復預設設定", "轉做原本的設定" },
        { "恢復預設設定？", "欲轉做原本的設定？" },
        { "確認恢復", "確定轉做原本" },
        { "退出遊戲", "關掉遊戲" },
        { "確定要退出遊戲嗎？", "敢欲關掉遊戲？" },
        { "確認退出", "確定關掉" },
        { "問題回饋", "問題回報" },
        { "請描述遇到的問題或建議，請勿填寫個人資料。", "請寫你拄著的問題抑是建議，毋通寫個人資料。" },
        { "輸入意見（最多 1000 字）", "寫意見（上濟 1000 字）" },
        { "送出意見", "送出意見" },
        { "正在送出意見…", "當咧送出意見…" },
        { "意見已送出，謝謝你的回饋。", "意見送出矣，多謝你的回報。" },
        { "意見尚未送出，請稍後再試。", "意見猶未送出，請等一下閣試。" },
        { "無法連線至回饋服務，請稍後再試。", "連袂著回報服務，請等一下閣試。" },
        { "變更後自動儲存，下次開啟遊戲也會保留。", "改了會家己存起來，後擺開遊戲嘛會留咧。" },
        { "已儲存：遊戲教學已開啟。", "存起來矣：遊戲的玩法有拍開。" },
        { "已儲存：遊戲教學已關閉。", "存起來矣：遊戲的玩法已經關起來。" },
        { "已儲存：所有關卡皆可遊玩。", "存起來矣：逐關攏會使耍。" },
        { "已儲存：依照通關進度解鎖。", "存起來矣：照過關的進度解鎖。" },
        { "已恢復預設設定並儲存。", "已經轉做原本的設定，閣存起來矣。" },
        { "遊戲已暫停", "遊戲暫停矣" },
        { "返回遊戲", "轉去遊戲" },
        { "回到遊戲主頁", "轉去遊戲首頁" },
        { "返回首頁", "轉去首頁" },
        { "返回主頁", "轉去首頁" },
        { "挑戰暫停", "挑戰暫停矣" },
        { "倒數與記憶展示已暫停。\n繼續後保留目前關卡與分數。", "倒數佮記牌攏暫停矣。\n繼續了後，這馬的關卡佮分數會留咧。" },
        { "返回遊戲時，會保留目前進度，\n從暫停的位置繼續遊戲。\n回到主頁則不儲存本次紀錄。", "轉去遊戲會留咧這馬的進度，\n對暫停的所在繼續耍。\n轉去首頁就袂存這擺的紀錄。" },
        { "返回遊戲時，會捨棄目前這一題，\n恢復到上一題完成時的剩餘時間，\n並重新產生相同難度的新題目。", "轉去遊戲會放棄這馬這題，\n轉到頂一題答了所賰的時間，\n閣出一題仝款難度的新題目。" },
        { "使用者名稱", "使用者的名" },
        { "選擇今天想了解的認知能力", "揀今仔日想欲了解的認知能力" },
        { "每項能力包含不同遊戲，左右滑動查看更多", "逐項能力有無仝的遊戲，左右滑會使看閣較濟" },
        { "左右滑動，找到喜歡的遊戲", "左右滑，揣你佮意的遊戲" },
        { "今天，一起玩點什麼？", "今仔日欲做伙耍啥物？" },
        { "遊戲讓生活\n更豐富", "有遊戲做伴\n生活閣較趣味" },
        { "與遊戲相伴\n天天都有好心情", "有遊戲做伴\n逐工攏有好心情" },
        { "每天一點小練習，累積自己的進步", "逐工練習一點仔，看家己慢慢仔進步" },
        { "注意力與抑制控制", "注意力佮抑制控制" },
        { "處理速度與視覺搜尋", "處理的速度佮用目睭揣" },
        { "執行功能與數字操作", "執行功能佮數字操作" },
        { "認知與動作互動", "認知佮動作互動" },
        { "視覺工作記憶", "目睭所看的工作記憶" },
        { "工作記憶與執行功能", "工作記憶佮執行功能" },
        { "語言理解", "理解語言" },
        { "生活常識判斷", "生活常識是非題" },
        { "顏色文字判斷", "判斷色水佮文字" },
        { "數字由小到大", "數字對細排到大" },
        { "數字加總", "數字加做伙" },
        { "數字組合加總", "揀數字加做伙" },
        { "翻牌記憶", "掀牌來記" },
        { "旋轉接水管", "斡水管來接水" },
        { "超市採購", "去超市買物件" },
        { "手勢打地鼠", "用手勢拍地鼠" },
        { "文字判斷", "看字判斷" },
        { "顏色文字判斷　查看", "判斷色水佮文字　看詳細" },
        { "數字由小到大　查看", "數字對細排到大　看詳細" },
        { "數字組合加總　查看", "揀數字加做伙　看詳細" },
        { "翻牌記憶　查看", "掀牌來記　看詳細" },
        { "旋轉接水管　查看", "斡水管來接水　看詳細" },
        { "超市採購　查看", "去超市買物件　看詳細" },
        { "手勢打地鼠　查看", "用手勢拍地鼠　看詳細" },
        { "文字判斷　查看", "看字判斷　看詳細" },
        { "圖形專注挑戰　開發中", "專心揣圖形　咧開發" },
        { "符號配對　開發中", "符號配對　咧開發" },
        { "順序規劃　開發中", "安排順序　咧開發" },
        { "動作追蹤　開發中", "綴動作　咧開發" },
        { "專注目標，排除不相關資訊的干擾", "專心看目標，莫予無關係的物件影響" },
        { "快速搜尋、辨認並依照規則完成操作", "緊揣、緊認，照規則做了" },
        { "規劃步驟、暫存資訊並修正策略", "安排步驟，先記咧資料，閣調整做法" },
        { "結合視覺注意、反應速度與手眼協調", "用目睭看、緊反應，手佮目睭配合" },
        { "短時間記住卡牌位置，並找出相同配對。", "緊記牌仔的位置，閣揣出仝款的一對。" },
        { "理解圖形方向與連接關係，規劃正確路徑。", "看圖形的方向佮按怎接，揣出著的路線。" },
        { "記住購物目標，搜尋商品並依需求完成任務。", "記咧欲買啥物，揣著物件，照要求買齊。" },
        { "閱讀題目、理解語意並判斷敘述是否正確。", "讀題目、看有意思，閣判斷講的是著抑是毋著。" },
        { "10 秒認知 RUSH，連擊挑戰最高分。", "10 秒認知 RUSH，連紲攻擊來挑戰上懸分。" },
        { "返回能力列表", "轉去能力列表" },
        { "返回主選單", "轉去主選單" },
        { "確定，開始遊戲", "確定，開始耍" },
        { "開始遊戲", "開始耍" },
        { "選擇關卡", "揀關卡" },
        { "生活常識問答", "生活常識是非題" },
        { "再玩一次", "閣耍一擺" },
        { "謝謝遊玩", "多謝你來耍" },
        { "錯", "毋著" },
        { "對", "著" },
        { "完成", "做了矣" },
        { "你好！答完後，我會看看你的遊戲表現。", "你好！答了後，我會看你的遊戲表現。" },
        { "每局有十題，題目會從題庫抽出。", "一局有十題，題目會對題庫抽出來。" },
        { "題目有五個主題，從居家安全到日常生活。", "題目有五款主題，對厝內的安全到日常生活。" },
        { "題庫有八十題，再玩一局可能遇到新題目。", "題庫有八十題，閣耍一局可能會拄著新題目。" },
        { "每題答完後，題目下方會補充一個小知識。", "逐題答了後，題目跤會補充一个小知識。" },
        { "想休息一下，可以按右上角的暫停鍵。", "想欲歇一下，會使按正頂爿的暫停鈕。" },
        { "答完一局後，可以看看自己的遊戲表現。", "答了一局，就會使看家己的遊戲表現。" },
        { "冷知識：一副撲克牌有四種花色。", "小知識：一副撲克牌有四款花色。" },
        { "冷知識：一年有十二個月，天數最少的是二月。", "小知識：一年有十二個月，上少工的月份是二月。" },
        { "答對了，真棒！", "答著矣，有夠好！" },
        { "沒關係，慢慢來。", "無要緊，慢慢仔來。" },
        { "表現很好，生活小知識都記得很清楚。", "表現真好，生活的小知識攏記甲真清楚。" },
        { "再玩一次，慢慢答就會更熟悉。", "閣耍一擺，慢慢仔答就會閣較熟似。" },
        { "可比較的紀錄還不夠。多玩幾次，就能看自己的表現。", "會當比較的紀錄猶未夠。閣耍幾擺，就會當看家己的表現。" },
        { "這一局的作答紀錄無法用來比較。下次還可以再試試。", "這局的作答紀錄無法度用來比較。後擺閣會使試看覓。" },
        { "這局作答紀錄不完整，先保留遊玩結果。", "這局的作答紀錄無完整，先共遊戲結果留咧。" },
        { "這局扣除提示或無效作答後，不足八題，先保留遊玩結果。", "這局扣掉有提示抑是無效的作答了後，無到八題，先共遊戲結果留咧。" },
        { "這局未通過紀錄品質或版本檢查，先保留遊玩結果。", "這局的紀錄品質抑是版本檢查無通過，先共遊戲結果留咧。" },
        { "最近兩局有效作答的正確率比先前低。下次可以照自己的步調作答。", "最近兩局有效作答的正確率比進前較低。後擺會使照家己的步調答。" },
        { "最近兩局有效作答的正確率比先前高。謝謝你繼續練習！", "最近兩局有效作答的正確率比進前較懸。多謝你繼續練習！" },
        { "這幾局有效作答的正確率，還沒有出現一致的變化。", "這幾局有效作答的正確率，猶未有一致的變化。" },
        { "最近兩局的正確率比先前低，沒關係，照自己的步調慢慢練習。", "最近兩局的正確率比進前較低，無要緊，照家己的步調慢慢仔練習。" },
        { "最近兩局的正確率比先前高，練習有進步，繼續加油！", "最近兩局的正確率比進前較懸，練習有進步，繼續加油！" },
        { "這局的正確率比前幾局低一些，別灰心，下次再慢慢試試。", "這局的正確率比進前幾局較低，毋免失志，後擺閣慢慢仔試看覓。" },
        { "這局的正確率比前幾局高，表現有進步，繼續加油！", "這局的正確率比進前幾局較懸，表現有進步，繼續加油！" },
        { "最近三局的正確率都在八成以上，表現很好，繼續保持！", "最近三局的正確率攏有八成以上，表現真好，繼續保持！" },
        { "最近三局還有不少題目可以練習，別灰心，我們一起繼續努力！", "最近三局猶有袂少題目會使練習，毋免失志，咱做伙繼續拍拚！" },
        { "最近三局的正確率有高有低，照自己的步調，繼續練習就好。", "最近三局的正確率有懸有低，照家己的步調，繼續練習就好。" },
        { "最近三局的正確率差距不大，謝謝你持續練習，繼續加油！", "最近三局的正確率差無濟，多謝你一直練習，繼續加油！" },
        { "最近兩局答對的題數比先前少。下次可以照自己的步調作答。", "最近兩局答著的題數比進前較少。後擺會使照家己的步調答。" },
        { "最近兩局答對的題數比先前多。謝謝你繼續練習！", "最近兩局答著的題數比進前較濟。多謝你繼續練習！" },
        { "這幾局的答對題數還沒有出現一致的變化。", "這幾局答著的題數猶未有一致的變化。" },
    };

    private static Regex translationPattern;

    private static void LoadTranslations()
    {
        if (translationPattern != null) return;
        var asset = Resources.Load<TextAsset>("LTCTaiwaneseTranslations");
        if (asset != null)
        {
            foreach (string line in asset.text.Split('\n'))
            {
                int tab = line.IndexOf('\t');
                if (tab > 0) Translations[line[..tab]] = line[(tab + 1)..].TrimEnd('\r');
            }
        }
        translationPattern = new Regex(string.Join("|", Translations.Keys
            .OrderByDescending(key => key.Length).Select(Regex.Escape)));
    }

    public static void BindTree(Transform root)
    {
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            var input = text.GetComponentInParent<TMP_InputField>(true);
            if (text.GetComponent<LTCLocalizedText>() != null ||
                (input != null && input.textComponent == text) ||
                !LTCInterfaceLanguage.ShouldTranslate(text.transform)) continue;
            if (Regex.IsMatch(text.text, @"[\u3400-\u9fff]"))
                Set(text, text.text);
        }
    }

    public static string GetTaiwanese(string mandarin)
    {
        if (string.IsNullOrEmpty(mandarin)) return string.Empty;
        LoadTranslations();
        return translationPattern.Replace(mandarin, match => Translations[match.Value]);
    }

    public static void Set(TMP_Text text, string mandarin, string taiwanese = null)
    {
        mandarin ??= string.Empty;
        if (!Application.isPlaying)
        {
            text.text = mandarin;
            return;
        }

        var binding = text.GetComponent<LTCLocalizedText>();
        if (binding == null) binding = text.gameObject.AddComponent<LTCLocalizedText>();
        binding.label = text;
        binding.mandarin = mandarin;
        binding.explicitTaiwanese = taiwanese != null;
        binding.taiwanese = taiwanese ?? GetTaiwanese(mandarin);
        binding.displayed = null;
        binding.Refresh();
    }

    private void OnEnable()
    {
        LTCGameLanguage.Changed += Refresh;
        Refresh();
    }

    private void OnDisable() => LTCGameLanguage.Changed -= Refresh;

    private void LateUpdate()
    {
        if (label == null || label.text == displayed) return;
        // Game controllers continue to own the Mandarin source, including changing scores and timers.
        mandarin = label.text;
        explicitTaiwanese = false;
        Refresh();
    }

    private void Refresh()
    {
        if (label == null) return;
        if (displayed != null && label.text != displayed)
        {
            mandarin = label.text;
            explicitTaiwanese = false;
        }
        if (!explicitTaiwanese) taiwanese = GetTaiwanese(mandarin);
        var language = LTCGameLanguage.Current;
        bool annotated = language == LTCGameLanguageMode.MandarinWithZhuyin &&
            LTCMandarinZhuyin.HasReading(mandarin);
        if (annotated != IsAnnotated)
        {
            if (annotated)
            {
                richText = label.richText;
                autoSizing = label.enableAutoSizing;
                fontSize = label.fontSize;
                fontSizeMin = label.fontSizeMin;
                fontSizeMax = label.fontSizeMax;
            }
            label.richText = annotated || richText;
            label.enableAutoSizing = annotated || autoSizing;
            label.fontSize = fontSize;
            label.fontSizeMin = annotated ? Mathf.Min(fontSizeMin, fontSize * .5f) : fontSizeMin;
            label.fontSizeMax = annotated && !autoSizing ? fontSize : fontSizeMax;
            IsAnnotated = annotated;
        }
        displayed = annotated ? LTCMandarinZhuyin.Annotate(mandarin) :
            language == LTCGameLanguageMode.Taiwanese ? taiwanese : mandarin;
        label.text = displayed;
    }
}
