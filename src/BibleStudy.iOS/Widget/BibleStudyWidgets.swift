// The widgets of BibleStudy on the iPhone (a WidgetKit extension, built by the IPA workflow with swiftc and put into the app's PlugIns folder).
//
// - "BibleStudy" on the lock screen, under the clock: a small round button with the BibleStudy symbol that only opens the app.
// - "Verse of the day" on the home screen (small, medium, large) and the lock screen: the verse over the landscape of its book, and what is next in
//   the reading plan.
// - "Continue reading" (small, medium, lock screen): the chapter one was reading, over its landscape; a tap opens it.
// - "Reading progress" (small, medium, lock screen): a ring for the whole Bible, both Testaments and the last seven days.
//   These two are in ReadingWidgets.swift, the list of all widgets is in WidgetList.swift.
// - the Live Activity while one reads (ReadingActivityView.swift).
//
// The extension cannot read the vault or the Bibles. The app writes a small file (widget.json, see MainWindow.Widgets.cs) into the folder it shares
// with the extension (an app group), with an entry for today and the next two weeks; the widget shows the entry of its day.
// Beside it lie the landscapes, drawn by the app (WidgetScenes.cs), as the app shows them behind a chapter.

import SwiftUI
import WidgetKit

// MARK: - The file the app writes

struct Snapshot: Decodable {
    let verseTitle: String
    let planTitle: String
    let openHint: String
    let noPlan: String
    let plan: PlanInfo?
    let days: [Day]
    // from here on missing in the file of an older app
    let language: String?
    let accent: [String]?
    let `continue`: ContinueInfo?
    let progress: ProgressInfo?
}

struct ContinueInfo: Decodable {
    let title: String
    let book: String
    let chapter: Int
    let line: String
    let read: Int
    let total: Int
    let color: String
    let scene: String?
}

struct ProgressInfo: Decodable {
    let title: String
    let read: Int
    let total: Int
    let line: String
    let otTitle: String
    let otRead: Int
    let otTotal: Int
    let ntTitle: String
    let ntRead: Int
    let ntTotal: Int
    let weekTitle: String
    let recent: [String: Int]   // "2027-01-01": chapters read on that day
    let streak: String?         // "5 days in a row", true while the last reading day is today or yesterday
    let streakUntil: String?
}

struct PlanInfo: Decodable {
    let name: String
    let read: Int
    let total: Int
}

struct Day: Decodable {
    let date: String
    let ref: String
    let text: String
    let translation: String
    let plan: String?
    let planHint: String?
    let scene: String?
}

enum SharedFile {
    static let wanted = "group.de.trofline.biblestudy"

    /// SideStore registers the group under the Apple ID that signs the app and may rename it: the real name is in the profile of the installed extension.
    static func groupNames() -> [String] {
        var names: [String] = []
        if let url = Bundle.main.url(forResource: "embedded", withExtension: "mobileprovision"),
           let data = try? Data(contentsOf: url),
           let raw = String(data: data, encoding: .isoLatin1),
           let from = raw.range(of: "<?xml"), let to = raw.range(of: "</plist>"), from.lowerBound < to.upperBound,
           let xml = String(raw[from.lowerBound..<to.upperBound]).data(using: .utf8),
           let profile = try? PropertyListSerialization.propertyList(from: xml, format: nil) as? [String: Any],
           let ent = profile["Entitlements"] as? [String: Any],
           let groups = ent["com.apple.security.application-groups"] as? [String] {
            names.append(contentsOf: groups.filter { $0.contains("de.trofline.biblestudy") })
        }
        names.append(wanted)
        return names
    }

    /// The folder with the sample data when the pictures for a check are drawn (Preview/render.swift).
    static var testFolder: URL?

    static func folders() -> [URL] {
        if let test = testFolder { return [test] }
        return groupNames().compactMap { FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: $0) }
    }

    static func read() -> Snapshot? {
        for dir in folders() {
            if let data = try? Data(contentsOf: dir.appendingPathComponent("widget.json")),
               let snap = try? JSONDecoder().decode(Snapshot.self, from: data) {
                return snap
            }
        }
        return nil
    }

    /// The landscape of a group of books ("scene1-Gospels"), by evening light or by night. Nil: none there, or switched off in the app.
    static func picture(_ scene: String?, dark: Bool) -> UIImage? {
        guard let scene else { return nil }
        for dir in folders() {
            if let image = UIImage(contentsOfFile: dir.appendingPathComponent("\(scene)-\(dark ? "dark" : "light").png").path) { return image }
        }
        return nil
    }
}

/// The few words that iOS shows before the app has written anything (the list of widgets), in the language of the iPhone.
func words(_ en: String, de: String, es: String, fr: String, ru: String) -> String {
    switch Locale.preferredLanguages.first?.prefix(2) {
    case "de": return de
    case "es": return es
    case "fr": return fr
    case "ru": return ru
    default: return en
    }
}

let openAppHint = words("Open BibleStudy once to fill this widget.", de: "Öffne BibleStudy einmal, damit das Widget gefüllt wird.", es: "Abre BibleStudy una vez para llenar este widget.",
                        fr: "Ouvrez BibleStudy une fois pour remplir ce widget.", ru: "Откройте BibleStudy один раз, чтобы заполнить виджет.")
let verseOfTheDay = words("Verse of the day", de: "Vers des Tages", es: "Versículo del día", fr: "Verset du jour", ru: "Стих дня")

// MARK: - Timeline

struct TodayEntry: TimelineEntry {
    let date: Date
    let snapshot: Snapshot?
    let day: Day?
}

struct TodayProvider: TimelineProvider {
    static func key(_ date: Date) -> String {
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .gregorian)
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = .current
        f.dateFormat = "yyyy-MM-dd"
        return f.string(from: date)
    }

    static func entry(_ date: Date, _ snap: Snapshot?) -> TodayEntry {
        let k = key(date)
        return TodayEntry(date: date, snapshot: snap, day: snap?.days.first { $0.date == k })
    }

    func placeholder(in context: Context) -> TodayEntry {
        TodayEntry(date: Date(), snapshot: nil, day: Day(date: "", ref: words("John 3:16", de: "Johannes 3:16", es: "Juan 3:16", fr: "Jean 3:16", ru: "Иоанна 3:16"), text: words("For God so loved the world …", de: "Denn also hat Gott die Welt geliebt …", es: "Porque de tal manera amó Dios al mundo …", fr: "Car Dieu a tant aimé le monde …", ru: "Ибо так возлюбил Бог мир …"), translation: "", plan: nil, planHint: nil, scene: nil))
    }

    func getSnapshot(in context: Context, completion: @escaping (TodayEntry) -> Void) {
        let snap = SharedFile.read()
        completion(snap == nil && context.isPreview ? placeholder(in: context) : Self.entry(Date(), snap))
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<TodayEntry>) -> Void) {
        let snap = SharedFile.read()
        let now = Date()
        let cal = Calendar.current
        // now, and each of the next midnights (the verse changes then); the file is read again every half hour, the app may have written a new one
        var entries = [Self.entry(now, snap)]
        var day = cal.startOfDay(for: now)
        for _ in 0..<3 {
            day = cal.date(byAdding: .day, value: 1, to: day)!
            entries.append(Self.entry(day, snap))
        }
        completion(Timeline(entries: entries, policy: .after(now.addingTimeInterval(30 * 60))))
    }
}

struct LauncherEntry: TimelineEntry { let date: Date }

struct LauncherProvider: TimelineProvider {
    func placeholder(in context: Context) -> LauncherEntry { LauncherEntry(date: Date()) }
    func getSnapshot(in context: Context, completion: @escaping (LauncherEntry) -> Void) { completion(LauncherEntry(date: Date())) }
    func getTimeline(in context: Context, completion: @escaping (Timeline<LauncherEntry>) -> Void) {
        completion(Timeline(entries: [LauncherEntry(date: Date())], policy: .never))
    }
}

// MARK: - Look

/// The colours of the app (light and dark).
extension Color {
    static let bsAccent = Color(UIColor { $0.userInterfaceStyle == .dark ? UIColor(red: 0.89, green: 0.71, blue: 0.37, alpha: 1) : UIColor(red: 0.54, green: 0.31, blue: 0.06, alpha: 1) })
    static let bsBackground = Color(UIColor { $0.userInterfaceStyle == .dark ? UIColor(red: 0.09, green: 0.10, blue: 0.13, alpha: 1) : UIColor(red: 1.0, green: 0.99, blue: 0.96, alpha: 1) })
    static let bsSurface = Color(UIColor { $0.userInterfaceStyle == .dark ? UIColor(red: 0.12, green: 0.15, blue: 0.18, alpha: 1) : UIColor(red: 0.96, green: 0.95, blue: 0.90, alpha: 1) })
}

extension Color {
    init?(hex: String) {
        guard hex.count == 7, let n = UInt32(hex.dropFirst(), radix: 16) else { return nil }
        self.init(red: Double(n >> 16 & 255) / 255, green: Double(n >> 8 & 255) / 255, blue: Double(n & 255) / 255)
    }
}

extension Snapshot {
    /// The accent colour chosen in the app, its version for this ground.
    func tint(_ scheme: ColorScheme) -> Color {
        guard let accent, accent.count == 2 else { return .bsAccent }
        return Color(hex: scheme == .dark ? accent[1] : accent[0]) ?? .bsAccent
    }
}

/// The landscape that fills a widget, darker where the words stand. Without one the plain ground of the app. iOS leaves it out by itself in the tinted look.
struct SceneGround: View {
    @Environment(\.colorScheme) var scheme
    let scene: String?
    var body: some View {
        if let image = SharedFile.picture(scene, dark: scheme == .dark) {
            GeometryReader { box in
                Image(uiImage: image).resizable().scaledToFill().frame(width: box.size.width, height: box.size.height).clipped()
                    // (from the left, where the words begin: the sun or the moon on the right keeps its light)
                    .overlay(LinearGradient(stops: [.init(color: .black.opacity(0.38), location: 0), .init(color: .black.opacity(0.2), location: 0.6), .init(color: .clear, location: 1)],
                                            startPoint: .leading, endPoint: .trailing))
                    .overlay(LinearGradient(colors: [.clear, .black.opacity(0.3)], startPoint: .center, endPoint: .bottom))
            }
        } else {
            Color.bsBackground
        }
    }
}

/// A plain bar. (The one of iOS has its own idea of its height.)
struct Bar: View {
    let share: Double
    let color: Color
    var ground: Color = .primary.opacity(0.14)
    var height: CGFloat = 5
    var body: some View {
        GeometryReader { box in
            ZStack(alignment: .leading) {
                Capsule().fill(ground)
                Capsule().fill(color).frame(width: share > 0 ? max(height, box.size.width * min(1, share)) : 0).widgetAccentable()
            }
        }
        .frame(height: height)
        .accessibilityHidden(true)
    }
}

struct Eyebrow: View {
    let text: String
    var color: Color = .bsAccent
    var body: some View {
        Text(text.uppercased()).font(.system(size: 10, weight: .bold)).tracking(0.6).foregroundStyle(color).lineLimit(1)
    }
}

struct TodayView: View {
    @Environment(\.widgetRenderingMode) var renderingMode
    @Environment(\.colorScheme) var scheme
    let entry: TodayEntry
    let family: WidgetFamily

    /// White words on the landscape; without it (or in the tinted look, where iOS takes it away) the colours of the system.
    var onPicture: Bool { renderingMode == .fullColor && SharedFile.picture(entry.day?.scene, dark: scheme == .dark) != nil }
    var ink: Color { onPicture ? .white : .primary }
    var soft: Color { onPicture ? .white.opacity(0.78) : .secondary }
    var head: Color { onPicture ? .white.opacity(0.85) : entry.snapshot?.tint(scheme) ?? .bsAccent }

    var body: some View {
        switch family {
        case .accessoryInline:
            Text(entry.day?.ref ?? "BibleStudy")
        case .accessoryRectangular:
            VStack(alignment: .leading, spacing: 1) {
                Text(entry.day?.ref ?? "BibleStudy").font(.headline).widgetAccentable().lineLimit(1)
                if let plan = entry.day?.plan { Text(plan).font(.caption).lineLimit(2) }
                else if let text = entry.day?.text, !text.isEmpty { Text(text).font(.caption).lineLimit(2) }
                else { Text(entry.snapshot?.openHint ?? openAppHint).font(.caption).lineLimit(2) }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .widgetURL(URL(string: entry.day?.plan != nil ? "biblestudy-widget://plan" : "biblestudy-widget://verse"))
        default:
            VStack(alignment: .leading, spacing: 6) {
                Eyebrow(text: entry.snapshot?.verseTitle ?? verseOfTheDay, color: head)
                if let day = entry.day {
                    Text(day.text.isEmpty ? day.ref : day.text).font(.system(family == .systemLarge ? .title2 : .callout, design: .serif).weight(.medium))
                        .foregroundStyle(ink).minimumScaleFactor(0.7).shadow(color: .black.opacity(onPicture ? 0.35 : 0), radius: 3, y: 1)
                    Spacer(minLength: 0)
                    if family == .systemLarge {
                        if !day.text.isEmpty { reference(day) }
                        if entry.snapshot != nil { Link(destination: URL(string: "biblestudy-widget://plan")!) { plan } }
                    } else {
                        HStack(spacing: 8) {
                            if !day.text.isEmpty { reference(day) }
                            Spacer(minLength: 0)
                            if family == .systemMedium, let label = day.plan { Link(destination: URL(string: "biblestudy-widget://plan")!) { chip(label) } }
                        }
                    }
                } else {
                    Text(entry.snapshot?.openHint ?? openAppHint).font(.callout).foregroundStyle(soft)
                    Spacer(minLength: 0)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .widgetURL(URL(string: "biblestudy-widget://verse"))
        }
    }

    func reference(_ day: Day) -> some View {
        Text(day.translation.isEmpty || family == .systemSmall ? day.ref : "\(day.ref) · \(day.translation)").font(.caption.weight(.semibold)).foregroundStyle(soft).lineLimit(1)
    }

    func chip(_ label: String) -> some View {
        Text(label).font(.caption.weight(.semibold)).foregroundStyle(ink).lineLimit(1).minimumScaleFactor(0.8)
            .padding(.horizontal, 10).padding(.vertical, 5).background(onPicture ? Color.black.opacity(0.5) : panel, in: Capsule())
    }

    /// In the tinted (and clear) home screen iOS paints every opaque colour in the one tint colour, so an opaque panel had the colour of its own text
    /// and the text could not be seen. There the panel is only a faint veil, whose alpha survives the tinting, and the text stays readable on it.
    var panel: Color { renderingMode == .fullColor && !onPicture ? Color.bsSurface : Color.white.opacity(onPicture ? 0.2 : 0.12) }

    /// The large widget: today's reading of the plan, or the invitation to choose one.
    var plan: some View {
        VStack(alignment: .leading, spacing: 6) {
            Eyebrow(text: entry.snapshot?.planTitle ?? "", color: head)
            if let p = entry.snapshot?.plan, let label = entry.day?.plan {
                Text(label).font(.subheadline.weight(.semibold)).foregroundStyle(ink).lineLimit(1).minimumScaleFactor(0.8)
                Bar(share: Double(p.read) / Double(max(1, p.total)), color: onPicture ? .white : entry.snapshot?.tint(scheme) ?? .bsAccent, ground: ink.opacity(0.2))
                Text(entry.day?.planHint ?? p.name).font(.caption2).foregroundStyle(soft).lineLimit(1)
            } else {
                Text(entry.snapshot?.noPlan ?? "").font(.caption).foregroundStyle(soft).lineLimit(2)
            }
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(panel, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
    }
}

/// The BibleStudy symbol of the app icon (an open book with a cross in front of it) as one plain shape, so that the lock screen can draw it
/// in its single colour like its own symbols. Drawn on a 100 × 100 grid; the pages leave a gap around the cross.
struct BibleStudyMark: Shape {
    func path(in rect: CGRect) -> Path {
        var pages = Path()
        // left and right page
        pages.move(to: CGPoint(x: 47, y: 40))
        pages.addCurve(to: CGPoint(x: 7, y: 35), control1: CGPoint(x: 37, y: 34), control2: CGPoint(x: 21, y: 32))
        pages.addLine(to: CGPoint(x: 7, y: 82))
        pages.addCurve(to: CGPoint(x: 47, y: 87), control1: CGPoint(x: 21, y: 79), control2: CGPoint(x: 37, y: 81))
        pages.closeSubpath()
        pages.move(to: CGPoint(x: 53, y: 40))
        pages.addCurve(to: CGPoint(x: 93, y: 35), control1: CGPoint(x: 63, y: 34), control2: CGPoint(x: 79, y: 32))
        pages.addLine(to: CGPoint(x: 93, y: 82))
        pages.addCurve(to: CGPoint(x: 53, y: 87), control1: CGPoint(x: 79, y: 79), control2: CGPoint(x: 63, y: 81))
        pages.closeSubpath()
        // the cover under the pages
        pages.move(to: CGPoint(x: 3, y: 40))
        pages.addLine(to: CGPoint(x: 3, y: 89))
        pages.addCurve(to: CGPoint(x: 50, y: 95), control1: CGPoint(x: 20, y: 86), control2: CGPoint(x: 38, y: 88))
        pages.addCurve(to: CGPoint(x: 97, y: 89), control1: CGPoint(x: 62, y: 88), control2: CGPoint(x: 80, y: 86))
        pages.addLine(to: CGPoint(x: 97, y: 40))
        pages.addLine(to: CGPoint(x: 94, y: 40))
        pages.addLine(to: CGPoint(x: 94, y: 85))
        pages.addCurve(to: CGPoint(x: 50, y: 91), control1: CGPoint(x: 79, y: 83), control2: CGPoint(x: 62, y: 85))
        pages.addCurve(to: CGPoint(x: 6, y: 85), control1: CGPoint(x: 38, y: 85), control2: CGPoint(x: 21, y: 83))
        pages.addLine(to: CGPoint(x: 6, y: 40))
        pages.closeSubpath()

        let gap = Self.cross(armTop: 6, bar: (24, 38), arm: (27, 73), width: 18, bottom: 72)
        let cross = Self.cross(armTop: 10, bar: (28, 36), arm: (31, 69), width: 10, bottom: 68)
        let mark = pages.cgPath.subtracting(gap.cgPath).union(cross.cgPath)

        let side = min(rect.width, rect.height)
        let t = CGAffineTransform(translationX: rect.midX - side / 2, y: rect.midY - side / 2).scaledBy(x: side / 100, y: side / 100)
        return Path(mark).applying(t)
    }

    /// A latin cross centred on x = 50: the upright from `armTop` to `bottom`, `width` wide; the crossbar from y `bar.0` to `bar.1`, x `arm.0` to `arm.1`.
    static func cross(armTop: CGFloat, bar: (CGFloat, CGFloat), arm: (CGFloat, CGFloat), width: CGFloat, bottom: CGFloat) -> Path {
        var p = Path()
        p.addRect(CGRect(x: 50 - width / 2, y: armTop, width: width, height: bottom - armTop))
        p.addRect(CGRect(x: arm.0, y: bar.0, width: arm.1 - arm.0, height: bar.1 - bar.0))
        return Path(p.cgPath.normalized())
    }
}

struct LauncherView: View {
    @Environment(\.widgetFamily) var family
    var body: some View {
        switch family {
        case .accessoryInline:
            Label("BibleStudy", systemImage: "book.closed.fill")
        default:
            ZStack {
                AccessoryWidgetBackground()
                BibleStudyMark().padding(9).widgetAccentable()
            }
        }
    }
}

// MARK: - Widgets

/// Hands the size of the widget to its view: a view that is given it can also be drawn for a check, outside of a widget.
struct Sized<Content: View>: View {
    @Environment(\.widgetFamily) var family
    @ViewBuilder let content: (WidgetFamily) -> Content
    var body: some View { content(family) }
}

struct TodayWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "BibleStudyToday", provider: TodayProvider()) { entry in
            Sized { TodayView(entry: entry, family: $0) }.containerBackground(for: .widget) { SceneGround(scene: entry.day?.scene) }
        }
        .configurationDisplayName(verseOfTheDay)
        .description(words("The verse of the day over its landscape, and today's reading from your plan.", de: "Der Vers des Tages vor seiner Landschaft und die heutige Lesung aus deinem Leseplan.",
                           es: "El versículo del día sobre su paisaje y la lectura de hoy de tu plan.", fr: "Le verset du jour sur son paysage et la lecture du jour de votre plan.",
                           ru: "Стих дня на фоне пейзажа и сегодняшнее чтение по вашему плану."))
        .supportedFamilies([.systemSmall, .systemMedium, .systemLarge, .accessoryRectangular, .accessoryInline])
    }
}

struct LauncherWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "BibleStudyLauncher", provider: LauncherProvider()) { _ in
            LauncherView().containerBackground(for: .widget) { Color.clear }.widgetURL(URL(string: "biblestudy-widget://open"))
        }
        .configurationDisplayName(words("Open BibleStudy", de: "BibleStudy öffnen", es: "Abrir BibleStudy", fr: "Ouvrir BibleStudy", ru: "Открыть BibleStudy"))
        .description(words("A button under the clock that starts BibleStudy.", de: "Ein Knopf unter der Uhr, der BibleStudy startet.", es: "Un botón bajo el reloj que abre BibleStudy.",
                           fr: "Un bouton sous l'heure qui lance BibleStudy.", ru: "Кнопка под часами, которая запускает BibleStudy."))
        .supportedFamilies([.accessoryCircular, .accessoryInline])
    }
}
