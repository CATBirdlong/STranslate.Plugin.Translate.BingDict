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

            // 始终在线请求 (运行时行为) — 使用宿主提供的 HttpService
            var html = await context.HttpService.GetAsync(url, null, cancellationToken);

            if (string.IsNullOrEmpty(html))
            {
                result.ResultType = DictionaryResultType.NoResult;
                return result;
            }

            var doc = await ParseDocumentAsync(html, cancellationToken);
            // 调用解析器
            result = ParseDocument(doc, word);

            // 2) 提取音标（可能存在多个元素：US / UK / plain）
            var phoneticNodes = doc.QuerySelectorAll(".qdef .hd_pr, .qdef .hd_prUS, .qdef .hd_prON, .hd_pr, .hd_prUS");
            foreach (var p in phoneticNodes)
            {
                var text = p.TextContent?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(text)) continue;

                var label = string.Empty;
                    var url = string.Format(UrlFormat, Uri.EscapeDataString(word));
                    // 始终在线请求 (运行时行为)
                    var html = await context.HttpService.GetAsync(url, null, cancellationToken);
                    if (string.IsNullOrEmpty(html))
                    {
                        result.ResultType = DictionaryResultType.NoResult;
                        return result;
                    }
                    var doc = await ParseDocumentAsync(html, cancellationToken);
                    result = ParseDocument(doc, word);
                    result.ResultType = DictionaryResultType.Success;
            var defNodes = doc.QuerySelectorAll(".qdef .df_div .de_li, .qdef .def, .qdef .df_wb_c, .qdef .df_div");
