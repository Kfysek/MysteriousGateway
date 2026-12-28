#if SELFTEST
using System.Net.Http;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Xml.Linq;
namespace MysteriousGateway;
public partial class MainWindow
{
    class Responses(string html,string next,int secondAge):HttpMessageHandler{
        public int Calls;
        public HashSet<string> Queries=new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            var uri=req.RequestUri!;
            Queries.Add(uri.Query.Split("mg_refresh=").Last());
            var reply=new HttpResponseMessage{RequestMessage=req,Content=new StringContent(Calls==0?html:next)};
            reply.Headers.Age=TimeSpan.FromSeconds(Calls++==0?120:secondAge);
            return Task.FromResult(reply);
        }
    }
    sealed class LocalCUO:HttpMessageHandler{
        public int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            var file=Directory.GetFiles(@"..\MG-OfflineCache").Single(p=>req.RequestUri!.AbsolutePath.EndsWith("/"+Path.GetFileName(p)+"_"+req.RequestUri.AbsolutePath[^32..]));
            Count++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){RequestMessage=req,Content=new StreamContent(File.OpenRead(file))});
        }
    }
    async Task TestCUO(XElement xml){
        string original=root;
        root=Path.Combine(Path.GetTempPath(),"MG-test-"+Guid.NewGuid());
        try{
            string folder=Path.GetDirectoryName(Client)!;
            Directory.CreateDirectory(folder);
            foreach(var item in xml.Descendants("file")){
                string name=item.Attribute("filename")!.Value;
                if(name!="ClassicUO.pdb")File.Copy(Path.Combine(@"..\MG-OfflineCache",name),Path.Combine(folder,name));
            }
            File.WriteAllText(Client,"old");
            string settings=Path.Combine(folder,"settings.json");
            string pluginFile=Razor;
            Directory.CreateDirectory(Path.GetDirectoryName(pluginFile)!);
            File.WriteAllText(pluginFile,"plugin");
            File.WriteAllText(settings,"custom");
            var release=await CompareCUO(xml);
            if(release.Files?.Length!=2)throw new Exception("CUO diff");
            var handler=new LocalCUO();
            using var http=new HttpClient(handler);
            var win=UpdateWindow();
            var row=win.Row("ClassicUO");
            SetResult(win,row,release);
            var button=((System.Windows.Controls.Grid)row.Parent).Children.OfType<System.Windows.Controls.Button>().Single();
            var blocked=Path.Combine(folder,"ClassicUO.pdb");
            Directory.CreateDirectory(blocked);
            await Save(win,button,release,row,http);
            if(File.ReadAllText(Client)!="old"||!button.IsEnabled)throw new Exception("rollback");
            Directory.Delete(blocked);
            await Save(win,button,release,row,http);
            if(handler.Count!=4||!(await CompareCUO(xml)).Current||File.ReadAllText(settings)!="custom"||File.ReadAllText(pluginFile)!="plugin")throw new Exception("CUO repair");
            win.Close();
        }finally{string temp=root;root=original;CleanRE(temp);}
    }
    async Task Extended(string raw)
    {
        foreach(string value in new[]{"Uruchamianie","Niedostępny","Dostępny","stale"}){
            var handler=new Responses(raw,raw.Replace("Dostępny",value=="stale"?"Dostępny":value),value=="stale"?30:0);
            using var client=new HttpClient(handler);
            var (read,_)=await Shard.Read(client);
            if(handler.Calls!=2||handler.Queries.Count!=2||read.State!=(value=="stale"?Shard.Unknown:value)||read.Available!=(value=="Dostępny"))throw new Exception(value);
        }
        if(Discover("X:\\missing",new[]{root})!=root||Discover(root,Array.Empty<string>())!=root)throw new Exception("folder");
        if(ParseMW("<a href='download/MWShard-8.0.9.exe'>x</a><a href='download/MWShard-8.0.10.exe'>y</a>")!=new Version(8,0,10))throw new Exception("MW version");
        var re=XElement.Parse("<item><version>1.0.0.17</version><url>https://github.com/UltimaTools/RazorEnhanced/releases/download/v1.0.0.17/RazorEnhanced-1.0.0.17.zip</url></item>");
        if(!CompareRE(re,"1.0.0.17").Current||CompareRE(re,"1.0.0.16").Package==null||CompareRE(re,"1.0.0.18").Package!=null)throw new Exception("RE version");
        var manifest=XElement.Parse(@"<releases><release name=""ClassicUO 1.1.1.0"" version=""1.1.1.0"" latest=""True"" beta=""False"">
		<files>
			<file filename=""ClassicUO.Assets.pdb"" hash=""b03422b13b17bf1384629cc1ac9e4fa5"" url=""a5/ClassicUO.Assets.pdb_b03422b13b17bf1384629cc1ac9e4fa5"" />
			<file filename=""ClassicUO.exe"" hash=""a8cb9782f2e6cb94d8381566894cd0f4"" url=""f4/ClassicUO.exe_a8cb9782f2e6cb94d8381566894cd0f4"" />
			<file filename=""ClassicUO.exe.config"" hash=""85a933acdcbe62992f8c0032a3d3d2ce"" url=""ce/ClassicUO.exe.config_85a933acdcbe62992f8c0032a3d3d2ce"" />
			<file filename=""ClassicUO.IO.pdb"" hash=""ed24efcb843aee3652fa6a5c234565ba"" url=""ba/ClassicUO.IO.pdb_ed24efcb843aee3652fa6a5c234565ba"" />
			<file filename=""ClassicUO.pdb"" hash=""569dccc6e23f109a2f192974e932b2b5"" url=""b5/ClassicUO.pdb_569dccc6e23f109a2f192974e932b2b5"" />
			<file filename=""ClassicUO.Renderer.pdb"" hash=""3f05821cc1281a5012a20c2b295a4509"" url=""09/ClassicUO.Renderer.pdb_3f05821cc1281a5012a20c2b295a4509"" />
			<file filename=""ClassicUO.Utility.pdb"" hash=""7919b1f602c91bd7cf6aa38cc93fdfc0"" url=""c0/ClassicUO.Utility.pdb_7919b1f602c91bd7cf6aa38cc93fdfc0"" />
			<file filename=""cuo.dll"" hash=""b8a790e550cc97ae8c5c6f932502e1ca"" url=""ca/cuo.dll_b8a790e550cc97ae8c5c6f932502e1ca"" />
			<file filename=""cuo.pdb"" hash=""3293a6d5a3e0d660243b410a6169fb15"" url=""15/cuo.pdb_3293a6d5a3e0d660243b410a6169fb15"" />
			<file filename=""cuoapi.dll"" hash=""a2b055e8580e8513d8f73f4f66afa2a0"" url=""a0/cuoapi.dll_a2b055e8580e8513d8f73f4f66afa2a0"" />
			<file filename=""FAudio.dll"" hash=""9eaf1b8ff0eec499fcdf04b523afd69c"" url=""9c/FAudio.dll_9eaf1b8ff0eec499fcdf04b523afd69c"" />
			<file filename=""FNA.dll.config"" hash=""a783503c99a2f0add408965cbdf0de21"" url=""21/FNA.dll.config_a783503c99a2f0add408965cbdf0de21"" />
			<file filename=""FNA.pdb"" hash=""99b761c8d6ea319f218398ad956932e1"" url=""e1/FNA.pdb_99b761c8d6ea319f218398ad956932e1"" />
			<file filename=""FNA3D.dll"" hash=""afbed79f3f68c5a30bc71409cbf70594"" url=""94/FNA3D.dll_afbed79f3f68c5a30bc71409cbf70594"" />
			<file filename=""libtheorafile.dll"" hash=""20cb361c6d30bc815f16483ee0729024"" url=""24/libtheorafile.dll_20cb361c6d30bc815f16483ee0729024"" />
			<file filename=""MP3Sharp.pdb"" hash=""20ddcfdcc298a5afa19d98c1aa1ff5c3"" url=""c3/MP3Sharp.pdb_20ddcfdcc298a5afa19d98c1aa1ff5c3"" />
			<file filename=""SDL3.dll"" hash=""df33c94a9bdc9a2d484f2405e289e6d6"" url=""d6/SDL3.dll_df33c94a9bdc9a2d484f2405e289e6d6"" />
			<file filename=""System.Buffers.dll"" hash=""ecdfe8ede869d2ccc6bf99981ea96400"" url=""00/System.Buffers.dll_ecdfe8ede869d2ccc6bf99981ea96400"" />
			<file filename=""System.Memory.dll"" hash=""f09441a1ee47fb3e6571a3a448e05baf"" url=""af/System.Memory.dll_f09441a1ee47fb3e6571a3a448e05baf"" />
			<file filename=""System.Numerics.Vectors.dll"" hash=""aaa2cbf14e06e9d3586d8a4ed455db33"" url=""33/System.Numerics.Vectors.dll_aaa2cbf14e06e9d3586d8a4ed455db33"" />
			<file filename=""System.Runtime.CompilerServices.Unsafe.dll"" hash=""c610e828b54001574d86dd2ed730e392"" url=""92/System.Runtime.CompilerServices.Unsafe.dll_c610e828b54001574d86dd2ed730e392"" />
			<file filename=""zlib.dll"" hash=""12180b59e1828516e42f801d25e48968"" url=""68/zlib.dll_12180b59e1828516e42f801d25e48968"" />
		</files>
	</release>
</releases>");
        await TestCUO(manifest);
        var cuo=await CompareCUO(manifest);
        if(!cuo.Current)throw new Exception("CUO files");
        var w=UpdateWindow();
        SetResult(w,w.Row("Patch MW"),Same("8.0.9",""));
        SetResult(w,w.Row("ClassicUO"),cuo);
        SetResult(w,w.Row("Razor Enhanced"),CompareRE(re,"1.0.0.16"));
        w.Show();w.UpdateLayout();
        var bmp=new RenderTargetBitmap(540,462,96,96,PixelFormats.Pbgra32);
        bmp.Render((FrameworkElement)w.Content);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create("updates-test.png"))encoder.Save(file);
        w.Close();
    }
}
#endif
