using System.Net.Http;
using System.Text.Json;
using STranslate.Plugin.Translate.BingDict.Providers;

if (args.Length == 0)
{
    Console.WriteLine("Usage: dotnet run --project tools/Runner -- <word>");
    return 1;
}

var word = args[0];
var url = $"https://www.bing.com/dict/search?q={Uri.EscapeDataString(word)}";
using var http = new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; STranslateTest/1.0)");
http.Timeout = TimeSpan.FromSeconds(20);

try
{
    var html = await http.GetStringAsync(url);
    var config = AngleSharp.Configuration.Default;
    var browsing = AngleSharp.BrowsingContext.New(config);
    var doc = await browsing.OpenAsync(req => req.Content(html));

    var result = BingHtmlScraper.ParseDocument(doc, word);
    var options = new JsonSerializerOptions { WriteIndented = true };
    var json = JsonSerializer.Serialize(result, options);
    Console.WriteLine(json);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error fetching/parsing: {ex.Message}");
    return 2;
}
