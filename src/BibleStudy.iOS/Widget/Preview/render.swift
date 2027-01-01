// Draws the widgets into pictures, so a change can be seen without putting them on a home screen by hand (.github/workflows/widgets.yml).
//   xcrun simctl spawn <device> render <folder with widget.json and the landscapes> <folder for the pictures>

import SwiftUI
import WidgetKit

@main
struct Render {
    @MainActor static func main() {
        let args = CommandLine.arguments
        SharedFile.testFolder = URL(fileURLWithPath: args[1])
        let out = URL(fileURLWithPath: args[2])
        guard let snap = SharedFile.read() else { print("widget.json cannot be read"); exit(1) }
        let day = Calendar.current.date(from: DateComponents(year: 2027, month: 1, day: 1, hour: 12))!
        let filled = TodayProvider.entry(day, snap), empty = TodayEntry(date: day, snapshot: nil, day: nil)
        var failed = false

        func draw<V: View, G: View>(_ name: String, _ size: CGSize, ground: G, _ view: V) {
            for scheme in [ColorScheme.dark, .light] {
                let card = view.padding(16).frame(width: size.width, height: size.height).background(ground).clipShape(RoundedRectangle(cornerRadius: 24, style: .continuous))
                    .padding(8).background(scheme == .dark ? Color(white: 0.2) : Color(white: 0.85)).environment(\.colorScheme, scheme)
                let trait = UITraitCollection(userInterfaceStyle: scheme == .dark ? .dark : .light)
                trait.performAsCurrent {
                    let renderer = ImageRenderer(content: card)
                    renderer.scale = 2
                    guard let data = renderer.uiImage?.pngData() else { print("no picture: \(name)"); failed = true; return }
                    try? data.write(to: out.appendingPathComponent("\(name)-\(scheme == .dark ? "dark" : "light").png"))
                }
            }
        }
        let sizes: [(String, WidgetFamily, CGSize)] = [("small", .systemSmall, CGSize(width: 158, height: 158)), ("medium", .systemMedium, CGSize(width: 338, height: 158)), ("large", .systemLarge, CGSize(width: 338, height: 354))]
        for (label, family, size) in sizes {
            draw("verse-\(label)", size, ground: SceneGround(scene: filled.day?.scene), TodayView(entry: filled, family: family))
            if family == .systemLarge { continue }
            draw("continue-\(label)", size, ground: SceneGround(scene: snap.continue?.scene), ContinueView(entry: filled, family: family))
            draw("progress-\(label)", size, ground: Color.bsBackground, ProgressWidgetView(entry: filled, family: family))
        }
        draw("continue-empty", sizes[0].2, ground: Color.bsBackground, ContinueView(entry: empty, family: .systemSmall))
        draw("lock-continue", CGSize(width: 190, height: 100), ground: Color.bsBackground, ContinueView(entry: filled, family: .accessoryRectangular))
        exit(failed ? 1 : 0)
    }
}
