using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>yt-dlp 的圖形介面。畫面在 UI/DownloadPage.cs。</summary>
public class DownloadTool : Tool
{
    public readonly Choice what, quality; public readonly Check subs, playlist; public readonly Text folder;
    public DownloadTool()
    {
        Id = "download"; Name = "yt-dlp 圖形化程式"; Cat = Cat.影片; Icon = "text-box"; Input = In.None; Desc = "開源工具 yt-dlp 的圖形操作介面";
        Keys = "yt-dlp 網址";
        what = Add(new Choice("輸出格式", "影片（MP4）", "聲音（MP3）", "聲音（M4A）"));
        quality = Add(new Choice("畫質", "最高", "1080p", "720p", "480p") { When = () => Video, Hint = "沒有這個畫質時，會挑最接近的" });
        subs = Add(new Check("一起存字幕（有中文、英文時）") { When = () => Video });
        playlist = Add(new Check("網址是播放清單時，處理整份清單"));
        folder = Add(new Text("儲存位置", "") { When = () => false });
    }
    public bool Video => what.V.StartsWith("影片");
    public string Folder => folder.V != "" ? folder.V : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public Ytdl.Options Options => new(Folder, Video ? "mp4" : what.V.Contains("M4A") ? "m4a" : "mp3", quality.V == "最高" ? "0" : quality.V.TrimEnd('p'), subs.V, playlist.V);
    public override void Run(Job job) { }
}
