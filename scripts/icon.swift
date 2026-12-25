// Draws the icons. Mac: swift scripts/icon.swift <folder.iconset>. iPhone, which cuts the corners itself: swift scripts/icon.swift <file.png>
import AppKit

let folder = URL(filePath: CommandLine.arguments[1])
func blend(_ from: Int, _ to: Int, _ start: CGFloat = 1, _ end: CGFloat = 1) -> CGGradient {
    func colour(_ rgb: Int, _ alpha: CGFloat) -> CGColor { CGColor(srgbRed: CGFloat(rgb >> 16) / 255, green: CGFloat(rgb >> 8 & 0xFF) / 255, blue: CGFloat(rgb & 0xFF) / 255, alpha: alpha) }
    return CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!, colors: [colour(from, start), colour(to, end)] as CFArray, locations: nil)!
}
func draw(_ pixels: Int, whole: Bool = false) -> Data {
    let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4,
                                  hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
    let context = NSGraphicsContext.current!.cgContext
    context.scaleBy(x: CGFloat(pixels) / 1024, y: CGFloat(pixels) / 1024)
    let plate = CGPath(roundedRect: CGRect(x: 100, y: 100, width: 824, height: 824), cornerWidth: 186, cornerHeight: 186, transform: nil)
    if whole {
        context.translateBy(x: 512, y: 512)
        context.scaleBy(x: 1024 / 824, y: 1024 / 824)
        context.translateBy(x: -512, y: -512)
    }
    context.addPath(whole ? CGPath(rect: CGRect(x: 0, y: 0, width: 1024, height: 1024), transform: nil) : plate)
    // Black, silver and a blue light.
    context.clip()
    let top = CGPoint(x: 512, y: 924), bottom = CGPoint(x: 512, y: 100), light = CGPoint(x: 512, y: 330)
    context.drawLinearGradient(blend(0x282B36, 0x05060A), start: top, end: bottom, options: [])
    context.drawRadialGradient(blend(0x0C6C9C, 0x0C6C9C, 0.65, 0), startCenter: light, startRadius: 0, endCenter: light, endRadius: 340, options: [])
    context.resetClip()

    context.move(to: CGPoint(x: 362, y: 672))
    context.addLine(to: CGPoint(x: 662, y: 672))
    context.addLine(to: CGPoint(x: 512, y: 442))
    context.closePath()
    let triangle = context.path!
    context.beginPath()
    let shape = triangle.union(triangle.copy(strokingWithWidth: 52, lineCap: .round, lineJoin: .round, miterLimit: 10))
    context.saveGState()
    context.addPath(shape)
    context.clip()
    context.drawLinearGradient(blend(0xFFFFFF, 0xA3ACBF), start: CGPoint(x: 512, y: 698), end: CGPoint(x: 512, y: 400), options: [])
    context.restoreGState()
    context.addPath(CGPath(roundedRect: CGRect(x: 324, y: 314, width: 376, height: 52), cornerWidth: 26, cornerHeight: 26, transform: nil))
    context.clip()
    context.drawLinearGradient(blend(0x38CDF8, 0x2563EB), start: CGPoint(x: 324, y: 340), end: CGPoint(x: 700, y: 340), options: [])
    return bitmap.representation(using: .png, properties: [:])!
}

if folder.pathExtension == "png" {
    // The store and the phone refuse an icon that can be seen through.
    let picture = NSBitmapImageRep(data: draw(1024, whole: true))!
    let flat = CGContext(data: nil, width: 1024, height: 1024, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)!
    flat.draw(picture.cgImage!, in: CGRect(x: 0, y: 0, width: 1024, height: 1024))
    try NSBitmapImageRep(cgImage: flat.makeImage()!).representation(using: .png, properties: [:])!.write(to: folder)
    exit(0)
}
try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
    try draw(size).write(to: folder.appending(path: "icon_\(size)x\(size).png"))
    try draw(size * 2).write(to: folder.appending(path: "icon_\(size)x\(size)@2x.png"))
}
