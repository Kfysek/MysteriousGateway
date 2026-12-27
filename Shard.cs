using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace MysteriousGateway;
public record Shard(string State, string Count)
{
    public TimeSpan Age {get;init;}
    public bool Available => State == "Dostępny";
    public const string Unknown="Brak danych";
    public static string Decode(byte[] bytes)
    {
        try { return new UTF8Encoding(false,true).GetString(bytes); }
        catch(DecoderFallbackException) { return Encoding.GetEncoding("iso-8859-2").GetString(bytes); }
    }

    public static Shard Parse(string html)
    {
        // The server can omit quotes and closing cell tags. Only accept the
        // immediate neighbour of a Status label; never search for a substring.
        var flags=RegexOptions.Singleline|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        var limit=TimeSpan.FromSeconds(1);
        html=Regex.Replace(html,@"<!--.*?-->|<(script|style|template|noscript)\b[^>]*>.*?</\1\s*>","",flags,limit);
        var cells=Regex.Matches(html,@"<(?<tag>/?(?:td|th|tr|table))\b[^>]*>",flags,limit);
        var labels=new List<string>();
        var players="—";
        string pending="";
        for(int i=0;i<cells.Count-1;i++){
            var tag=cells[i].Groups["tag"].Value.ToLowerInvariant();
            if(tag=="/td"||tag=="/th")continue;
            if(tag!="td"&&tag!="th"){pending="";continue;}
            int start=cells[i].Index+cells[i].Length;
            int len=cells[i+1].Index-start;
            if(len>4096){pending="";continue;}
            string v=WebUtility.HtmlDecode(Regex.Replace(html.Substring(start,len),"<[^>]*>","",flags,limit)).Trim();
            if(pending=="Status")labels.Add(v);
            if(pending=="Graczy" && Regex.Match(v,@"^\d+\b") is {Success:true} n)players=n.Value;
            pending=v.TrimEnd(':').TrimEnd();
        }
        var state=labels.Count==1 ? labels[0] : "";
        return new(state switch {
            "Dostępny" or "Uruchamianie" or "Niedostępny"=>state,
            "Niedostepny"=>"Niedostępny", _=>Unknown},players);
    }

    public static async Task<(Shard status,string detail)> Read(HttpClient http)
    {
        string error="";
        for(int attempt=0;attempt<2;attempt++){
            string path=attempt==0?"":"index.php?exec=show_download";
            if(attempt>0)await Task.Delay(750);
            try{
                using var req=new HttpRequestMessage(HttpMethod.Get,"https://mw-shard.pl/"+path+(path.Contains('?')?"&":"?")+"mg_refresh="+Guid.NewGuid().ToString("N"));
                req.Headers.CacheControl=new(){NoCache=true,NoStore=true,MaxAge=TimeSpan.Zero};
                req.Headers.Accept.ParseAdd("text/html");
                req.Headers.AcceptLanguage.ParseAdd("pl-PL,pl;q=0.9");
                using var res=await http.SendAsync(req);
                var uri=res.RequestMessage?.RequestUri;
                if(uri?.Scheme!="https"||uri.Host is not ("mw-shard.pl" or "www.mw-shard.pl"))
                    return (new(Unknown,"—"),"Nieoczekiwany adres odpowiedzi MW.");
                if(res.Headers.Age>=TimeSpan.FromSeconds(30)){
                    error="MW zwróciło stary odczyt. Ponawiam za 10 s.";
                    continue;
                }
                if(!res.IsSuccessStatusCode){
                    error=$"Strona MW zwróciła HTTP {(int)res.StatusCode}.";
                    if((int)res.StatusCode is 403 or 429)break;
                    continue;
                }
                var html=Decode(await res.Content.ReadAsByteArrayAsync());
                var status=Parse(html);
                if(status.State!=Unknown)return (status with { Age=res.Headers.Age??TimeSpan.Zero },"");
                error="Nie rozpoznano statusu w tabeli MW.";
                if(html.Contains("Status",StringComparison.OrdinalIgnoreCase))break;
            }catch(TaskCanceledException){error="Strona MW nie odpowiedziała w ciągu 10 s.";continue;}
            catch(HttpRequestException ex){error="Połączenie z MW • "+ex.HttpRequestError;continue;}
            catch(Exception ex){error="Odczyt MW • "+ex.GetType().Name;break;}
        }
        return (new(Unknown,"—"),error);
    }
}
