using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace STranslate.Plugin.Translate.BingDict.Providers;

using STranslate.Plugin.Translate.BingDict;

/// <summary>
/// 基于 HTML 的 Bing 词典抓取器（骨架实现）。
/// 目前实现为最小可用版本：拉取 HTML 并尝试从页面标题填充单词。
/// 后续应替换为 AngleSharp 解析并使用本仓库内的 fixtures 进行选择器调试。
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
            var html = await context.HttpService.GetAsync(url, null, cancellationToken);

            if (string.IsNullOrEmpty(html))
            {
                result.ResultType = DictionaryResultType.NoResult;
                return result;
            }

            // 尝试从 <title> 中提取单词（这是最基本的回退）
            var m = Regex.Match(html, "<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (m.Success)
            {
                var title = Regex.Replace(m.Groups[1].Value, "\\s*-\\s*Bing.*$", "", RegexOptions.IgnoreCase).Trim();
                result.Text = string.IsNullOrEmpty(title) ? word : title;
                result.ResultType = DictionaryResultType.Success;
            }
            else
            {
                result.Text = word;
                result.ResultType = DictionaryResultType.NoResult;
            }

            // TODO: 使用 AngleSharp 或 HtmlAgilityPack 精确解析页面 DOM，提取音标、释义、例句和变形
        }
        catch (Exception)
        {
            result.ResultType = DictionaryResultType.NoResult;
        }

        return result;
    }
}
