using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace STranslate.Plugin.Translate.BingDict;

public static class ParserUtils
{
    /// <summary>
    /// 将 Bing API 的 JSON 响应解析到传入的 DictionaryResult 中。
    /// 返回 true 表示解析并填充了数据；false 表示无结果。
    /// </summary>
    public static bool ParseBingApiJson(string response, DictionaryResult result, Settings settings)
    {
        if (string.IsNullOrEmpty(response)) return false;

        var jsonDoc = JsonDocument.Parse(response);
        var root = jsonDoc.RootElement;

        if (!root.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
        {
            return false;
        }

        var firstValue = value[0];

        if (!firstValue.TryGetProperty("name", out var name) ||
            name.GetString() is not string word ||
            string.IsNullOrEmpty(word) ||
            !firstValue.TryGetProperty("meaningGroups", out var meaningGroups) ||
            meaningGroups.GetArrayLength() == 0)
        {
            return false;
        }

        result.Text = word;
        result.ResultType = DictionaryResultType.Success;

        var audioUrl = firstValue.TryGetProperty("pronunciationAudio", out var audio) && audio.TryGetProperty("contentUrl", out var url)
            ? url.GetString() ?? string.Empty
            : string.Empty;

        foreach (var group in meaningGroups.EnumerateArray())
        {
            if (!group.TryGetProperty("partsOfSpeech", out var partsOfSpeech) || partsOfSpeech.GetArrayLength() == 0)
                continue;

            var firstPartOfSpeech = partsOfSpeech[0];
            var posName = firstPartOfSpeech.TryGetProperty("name", out var posNameElement) ? posNameElement.GetString() : string.Empty;
            var posDesc = firstPartOfSpeech.TryGetProperty("description", out var posDescElement) ? posDescElement.GetString() : string.Empty;

            // 提取音标
            if (posDesc?.Equals("发音") == true && !string.IsNullOrEmpty(posName))
            {
                if (group.TryGetProperty("meanings", out var meanings) && meanings.GetArrayLength() > 0 &&
                    meanings[0].TryGetProperty("richDefinitions", out var richDefs) && richDefs.GetArrayLength() > 0 &&
                    richDefs[0].TryGetProperty("fragments", out var fragments) && fragments.GetArrayLength() > 0 &&
                    fragments[0].TryGetProperty("text", out var phoneticText))
                {
                    var label = Util.IsChinese(word) ? "zh" :
                                posName.Equals("UK", StringComparison.OrdinalIgnoreCase) ? "uk" :
                                posName.Equals("US", StringComparison.OrdinalIgnoreCase) ? "us" :
                                string.Empty;

                    if (!string.IsNullOrEmpty(label))
                    {
                        result.Symbols.Add(new Symbol
                        {
                            Label = label,
                            Phonetic = phoneticText.GetString() ?? string.Empty,
                            // AudioUrl = audioUrl
                        });
                    }
                }
                continue;
            }

            // 提取例句
            if (settings.EnableSentenceExample && posDesc == "例句")
            {
                ProcessSentences(group, result);
                continue;
            }

            // 提取变形
            if (posName == "变形")
            {
                ProcessInflections(group, result);
                continue;
            }

            // 过滤掉非释义内容
            string[] skipDescriptions = new[] { "分类词典", "词组", "权威英汉双解", "权威英汉双解发音" };
            if (skipDescriptions.Contains(posDesc))
            {
                continue;
            }

            // 提取释义
            var meansList = new List<string>();
            if (group.TryGetProperty("meanings", out var meaningArray))
            {
                foreach (var meaning in meaningArray.EnumerateArray())
                {
                    if (meaning.TryGetProperty("richDefinitions", out var richDefs))
                    {
                        foreach (var def in richDefs.EnumerateArray())
                        {
                            if (def.TryGetProperty("fragments", out var fragments))
                            {
                                foreach (var fragment in fragments.EnumerateArray())
                                {
                                    if (fragment.TryGetProperty("text", out var text))
                                    {
                                        var meanText = text.GetString();
                                        if (!string.IsNullOrEmpty(meanText))
                                        {
                                            meansList.Add(meanText);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            var convertPosName = ConvertPartOfSpeech(posName ?? string.Empty);
            if (meansList.Count > 0 && !string.IsNullOrEmpty(convertPosName))
            {
                var existMean = result.DictMeans.FirstOrDefault(d => d.PartOfSpeech == convertPosName);
                if (existMean == null)
                {
                    result.DictMeans.Add(new DictMean
                    {
                        PartOfSpeech = convertPosName,
                        Means = new ObservableCollection<string>(meansList)
                    });
                }
            }
        }

        return result.DictMeans.Count > 0 || result.Symbols.Count > 0 || result.Sentences.Count > 0;
    }

    public static void ProcessSentences(JsonElement sentenceGroup, DictionaryResult result)
    {
        if (!sentenceGroup.TryGetProperty("meanings", out var meanings) || meanings.GetArrayLength() == 0)
            return;

        var firstMeaning = meanings[0];
        if (!firstMeaning.TryGetProperty("richDefinitions", out var richDefinitions))
            return;

        foreach (var def in richDefinitions.EnumerateArray())
        {
            if (!def.TryGetProperty("examples", out var examples) || examples.ValueKind != JsonValueKind.Array)
                continue;

            var sentencePair = new List<string>();
            foreach (var example in examples.EnumerateArray())
            {
                var line = example.GetString();
                if (string.IsNullOrEmpty(line)) continue;

                if (Guid.TryParse(line, out _)) continue;

                var cleanedLine = line;
                cleanedLine = Regex.Replace(cleanedLine, @"{\d+#(.*?)\$\d+}", "$1");
                cleanedLine = Regex.Replace(cleanedLine, @"{#*\*?\{\d+#(.*?)\$\d+\}\*\$+}", "$1");
                cleanedLine = Regex.Replace(cleanedLine, @"{[^}]*}", "");

                sentencePair.Add(cleanedLine);

                if (sentencePair.Count == 2)
                {
                    if (result.Sentences.Count >= 2) continue;
                    result.Sentences.Add($"{sentencePair[0]}\n{sentencePair[1]}");
                    sentencePair.Clear();
                }
            }
        }
    }

    public static void ProcessInflections(JsonElement inflectionGroup, DictionaryResult result)
    {
        if (!inflectionGroup.TryGetProperty("meanings", out var meanings) || meanings.GetArrayLength() == 0 ||
            !meanings[0].TryGetProperty("richDefinitions", out var richDefinitions) || richDefinitions.GetArrayLength() == 0 ||
            !richDefinitions[0].TryGetProperty("fragments", out var fragments))
            return;

        foreach (var fragment in fragments.EnumerateArray())
        {
            if (!fragment.TryGetProperty("text", out var textEle) || textEle.GetString() is not string text) continue;

            var parts = text.Split('：');
            if (parts.Length != 2) continue;

            var key = parts[0];
            var value = parts[1];

            switch (key)
            {
                case "复数":
                    result.Plurals.Add(value);
                    break;
                case "过去式":
                    result.PastTense.Add(value);
                    break;
                case "过去分词":
                    result.PastParticiple.Add(value);
                    break;
                case "现在分词":
                    result.PresentParticiple.Add(value);
                    break;
                case "一般现在时":
                    result.ThirdPersonSingular.Add(value);
                    break;
                case "比较级":
                    result.Comparative.Add(value);
                    break;
                case "最高级":
                    result.Superlative.Add(value);
                    break;
            }
        }
    }

    public static string ConvertPartOfSpeech(string value)
    {
        return value switch
        {
            "形容词" => "adj.",
            "副词" => "adv.",
            "动词" => "v.",
            "系动词" => "linkv.",
            "助动词" => "auxv.",
            "情态动词" => "modalv.",
            "名词" => "n.",
            "代词" => "pron.",
            "介词" => "prep.",
            "连词" => "conj.",
            "感叹词" => "int.",
            "限定词" => "det.",
            "冠词" => "art.",
            "缩写" => "abbr.",
            "不定词" => "inf.",
            "分词" => "part.",
            "数词" => "num.",
            "网络" => "Web",
            _ => value
        };
    }
}
