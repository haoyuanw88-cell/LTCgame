using System;
using UnityEngine;

public enum LTCGameLanguageMode
{
    Mandarin,
    MandarinWithZhuyin,
    Taiwanese
}

public static class LTCGameLanguage
{
    private const string PreferenceKey = "LTC_GameLanguage";
    public static event Action Changed;

    public static LTCGameLanguageMode Current
    {
        get => PlayerPrefs.GetString(PreferenceKey) switch
        {
            "zh-TW-zhuyin" => LTCGameLanguageMode.MandarinWithZhuyin,
            "nan-TW" => LTCGameLanguageMode.Taiwanese,
            _ => LTCGameLanguageMode.Mandarin
        };
        set
        {
            if (value == Current) return;
            PlayerPrefs.SetString(PreferenceKey, value switch
            {
                LTCGameLanguageMode.MandarinWithZhuyin => "zh-TW-zhuyin",
                LTCGameLanguageMode.Taiwanese => "nan-TW",
                _ => "zh-TW"
            });
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
