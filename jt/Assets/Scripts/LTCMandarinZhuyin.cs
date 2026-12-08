using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

internal static class LTCMandarinZhuyin
{
    private static readonly Regex HanText = new(@"[\u3400-\u9fff]+");
    private static Dictionary<string, string[]> readings;

    public static bool HasReading(string text)
    {
        foreach (Match match in HanText.Matches(text))
            foreach (char character in match.Value)
                if (Readings.ContainsKey(character.ToString())) return true;
        return false;
    }

    public static string Annotate(string text)
    {
        return HanText.Replace(text, match =>
        {
            var annotated = new StringBuilder();
            Readings.TryGetValue(match.Value, out var syllables);
            for (int i = 0; i < match.Value.Length; i++)
            {
                // TMP can wrap between cells. Each cell keeps its Han character and reading together.
                if (i > 0) annotated.Append('\u200b');
                string syllable;
                if (syllables != null) syllable = syllables[i];
                else if (Readings.TryGetValue(match.Value[i].ToString(), out var single)) syllable = single[0];
                else { annotated.Append(match.Value[i]); continue; }
                AppendCharacter(annotated, match.Value[i], syllable);
            }
            return annotated.ToString();
        });
    }

    private static void AppendCharacter(StringBuilder text, char han, string syllable)
    {
        bool neutral = syllable[0] == '˙';
        int first = neutral ? 1 : 0;
        char last = syllable[^1];
        bool hasSideTone = last is 'ˊ' or 'ˇ' or 'ˋ';
        int count = syllable.Length - first - (hasSideTone ? 1 : 0);
        const float rowSpacing = .85f;
        float top = (neutral ? .58f : .85f) + (count - 1) * rowSpacing * .5f;

        text.Append("<nobr>").Append(han).Append("<size=30%><mspace=1em>");
        if (neutral)
        {
            AppendSymbol(text, '˙', top + .66f);
            text.Append("<space=-1em>");
        }
        for (int i = 0; i < count; i++)
        {
            AppendSymbol(text, syllable[first + i], top - rowSpacing * i);
            // Reuse the same horizontal slot for each vertically offset symbol.
            if (i < count - 1) text.Append("<space=-1em>");
        }
        text.Append("</mspace>");
        if (hasSideTone)
        {
            text.Append("<mspace=.55em>");
            AppendSymbol(text, last, top - rowSpacing * (count - 1));
            text.Append("</mspace>");
        }
        else
        {
            text.Append("<space=.55em>");
        }
        text.Append("</size></nobr>");
    }

    private static void AppendSymbol(StringBuilder text, char symbol, float offset)
    {
        text.Append("<voffset=")
            .Append(offset.ToString("0.###", CultureInfo.InvariantCulture))
            .Append("em>").Append(symbol).Append("</voffset>");
    }

    private static Dictionary<string, string[]> Readings
    {
        get
        {
            if (readings != null) return readings;
            readings = new Dictionary<string, string[]>();
            var asset = Resources.Load<TextAsset>("LTCMandarinPronunciations");
            if (asset == null) return readings;
            foreach (string line in asset.text.Split('\n'))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string[] syllables = line[(tab + 1)..].TrimEnd('\r')
                    .Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                if (syllables.Length == tab) readings[line[..tab]] = syllables;
            }
            return readings;
        }
    }
}
