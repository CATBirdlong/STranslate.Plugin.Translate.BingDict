using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp;
using AngleSharp.Dom;

namespace STranslate.Plugin.Translate.BingDict.Providers;

using STranslate.Plugin.Translate.BingDict;

/// <summary>
/// 基于 HTML 的 Bing 词典抓取器（AngleSharp 实现）。
/// 使用仓库内已保存的 fixtures 进行选择器调试时，会优先解析本地文件。
/// </summary>
public class BingHtmlScraper : IDictionaryProvider
{
    private const string UrlFormat = "https://www.bing.com/dict/search?q={0}";

    public async Task<DictionaryResult> LookupAsync(string word, IPluginContext context, CancellationToken cancellationToken = default)
    {
        var result = new DictionaryResult();

        try
        {
            var url = string.Format(UrlFormat, Uri.EscapeDataString(word));

            // 尝试使用本地 fixture（若存在）——文件名模式: "{word} - Search 词典.html"
            string localPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? string.Empty, $"{word} - Search 词典.html");
            string html;

            if (System.IO.File.Exists(localPath))
            {
                html = await System.IO.File.ReadAllTextAsync(localPath, cancellationToken);
            }
            else
            {
                html = await context.HttpService.GetAsync(url, null, cancellationToken);
            }

            if (string.IsNullOrEmpty(html))
            {
                result.ResultType = DictionaryResultType.NoResult;
                return result;
            }

            var config = Configuration.Default;
            var browsing = BrowsingContext.New(config);
            var doc = await browsing.OpenAsync(req => req.Content(html), cancellationToken);

            // 1) 提取单词标题
            var wordElem = doc.QuerySelector(".qdef .hd_div") ?? doc.QuerySelector(".hd_div") ?? doc.QuerySelector("title");
            result.Text = (wordElem?.TextContent ?? word).Trim();

            // 2) 提取音标（可能存在多个元素：US / UK / plain）
            var phoneticNodes = doc.QuerySelectorAll(".qdef .hd_pr, .qdef .hd_prUS, .qdef .hd_prON, .hd_pr, .hd_prUS");
            foreach (var p in phoneticNodes)
            {
                var text = p.TextContent?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(text)) continue;

                var label = string.Empty;
                var cls = p.ClassName ?? string.Empty;
                if (cls.IndexOf("hd_prUS", StringComparison.OrdinalIgnoreCase) >= 0) label = "us";
                else if (cls.IndexOf("hd_pr", StringComparison.OrdinalIgnoreCase) >= 0 && cls.IndexOf("US", StringComparison.OrdinalIgnoreCase) >= 0) label = "us";
                else if (cls.IndexOf("UK", StringComparison.OrdinalIgnoreCase) >= 0 || cls.IndexOf("hd_prUK", StringComparison.OrdinalIgnoreCase) >= 0) label = "uk";
                else if (Util.IsChinese(result.Text)) label = "zh";

                result.Symbols.Add(new Symbol { Label = label, Phonetic = text });
            }

            // 3) 提取释义（按词性分组）
            // 常见 container: .qdef .df_div .de_li 或 .qdef .def
            var defNodes = doc.QuerySelectorAll(".qdef .df_div .de_li, .qdef .def, .qdef .df_wb_c, .qdef .df_div");
            foreach (var dn in defNodes)
            {
                var text = dn.TextContent?.Trim();
                if (string.IsNullOrEmpty(text)) continue;

                // 尝试从附近节点确定词性（.pos / .de_title 等）
                var posNode = dn.QuerySelector(".pos") ?? dn.ParentElement?.QuerySelector(".pos") ?? dn.ParentElement?.ParentElement?.QuerySelector(".pos");
                var posName = posNode?.TextContent?.Trim() ?? string.Empty;
                var converted = ParserUtils.ConvertPartOfSpeech(posName ?? string.Empty);

                if (string.IsNullOrEmpty(converted)) converted = posName;

                if (!string.IsNullOrEmpty(converted))
                {
                    var exist = result.DictMeans.FirstOrDefault(d => d.PartOfSpeech == converted);
                    if (exist == null)
                    {
                        var means = new System.Collections.ObjectModel.ObservableCollection<string> { CleanText(text) };
                        result.DictMeans.Add(new DictMean { PartOfSpeech = converted, Means = means });
                    }
                    else
                    {
                        exist.Means.Add(CleanText(text));
                    }
                }
            }

            // 4) 提取例句
            var exampleNodes = doc.QuerySelectorAll(".li_ex, .li_exs, .sen_en, .sen_cn, .sen_con, .li_ex .sen_en, .li_ex .sen_cn");
            var sentencePair = new System.Collections.Generic.List<string>();
            foreach (var ex in exampleNodes)
            {
                var raw = ex.TextContent?.Trim();
                if (string.IsNullOrEmpty(raw)) continue;

                // 清理格式标签
                var cleaned = Regex.Replace(raw, "{\\d+#(.*?)\\$\\d+}", "$1");
                cleaned = Regex.Replace(cleaned, "{#*\\*?\\{\\d+#(.*?)\\$\\d+\\}\\*\\$+}", "$1");
                cleaned = Regex.Replace(cleaned, "{[^}]*}", "");

                sentencePair.Add(cleaned);
                if (sentencePair.Count == 2)
                {
                    if (result.Sentences.Count < 2)
                    {
                        result.Sentences.Add($"{sentencePair[0]}\n{sentencePair[1]}");
                    }
                    sentencePair.Clear();
                }
            }

            // 5) 提取变形
            var infNodes = doc.QuerySelectorAll(".infle, .infle a, .infle_pro, .infle_pro a");
            foreach (var node in infNodes)
            {
                var txt = node.TextContent?.Trim();
                if (string.IsNullOrEmpty(txt)) continue;

                var parts = txt.Split(new[] { '：', ':' }, 2);
                if (parts.Length != 2) continue;
                var key = parts[0].Trim();
                var value = parts[1].Trim();

                switch (key)
                {
                    case "复数": result.Plurals.Add(value); break;
                    case "过去式": result.PastTense.Add(value); break;
                    case "过去分词": result.PastParticiple.Add(value); break;
                    case "现在分词": result.PresentParticiple.Add(value); break;
                    case "一般现在时": result.ThirdPersonSingular.Add(value); break;
                    case "比较级": result.Comparative.Add(value); break;
                    case "最高级": result.Superlative.Add(value); break;
                }
            }

            result.ResultType = DictionaryResultType.Success;
        }
        catch (Exception)
        {
            result.ResultType = DictionaryResultType.NoResult;
        }

        return result;
    }

    private static string CleanText(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var s = Regex.Replace(text, "\\s+", " ").Trim();
        s = Regex.Replace(s, "^[：:\\-\\s]+|[：:\\-\\s]+$", "");
        return s;
    }
}
