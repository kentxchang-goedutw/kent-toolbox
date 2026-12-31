namespace ToolBox.Core;
/// <summary>一行辨識結果和它在圖片上的位置（像素，左上角原點）。</summary>
public record OcrLine(string Text, double X, double Y, double W, double H);
