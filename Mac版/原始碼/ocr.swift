// 文字辨識小程式：ocr 圖片路徑 → 每行「左 上 寬 高 文字」（以圖片像素計，定位字元分隔）
import Foundation
import Vision
import ImageIO

guard CommandLine.arguments.count > 1,
      let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: CommandLine.arguments[1]) as CFURL, nil),
      let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
    FileHandle.standardError.write("無法讀取圖片".data(using: .utf8)!)
    exit(1)
}
let request = VNRecognizeTextRequest()
request.recognitionLevel = .accurate
request.recognitionLanguages = ["zh-Hant", "en-US"]
request.usesLanguageCorrection = true
do { try VNImageRequestHandler(cgImage: image, options: [:]).perform([request]) }
catch {
    FileHandle.standardError.write(error.localizedDescription.data(using: .utf8)!)
    exit(1)
}
let w = Double(image.width), h = Double(image.height)
for observation in request.results ?? [] {
    guard let best = observation.topCandidates(1).first else { continue }
    let box = observation.boundingBox   // 原點在左下角，0–1
    let text = best.string.replacingOccurrences(of: "\t", with: " ")
    print("\(box.minX * w)\t\((1 - box.maxY) * h)\t\(box.width * w)\t\(box.height * h)\t\(text)")
}
