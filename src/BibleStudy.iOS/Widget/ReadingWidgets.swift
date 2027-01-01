// "Continue reading" and "Reading progress": the chapter one was reading, and how far one has come in the Bible.
// Both read the same file as the verse of the day (BibleStudyWidgets.swift).

import SwiftUI
import WidgetKit

// MARK: - Continue reading

let continueReading = words("Continue reading", de: "Weiterlesen", es: "Seguir leyendo", fr: "Reprendre la lecture", ru: "Продолжить чтение")

struct ContinueView: View {
    @Environment(\.widgetRenderingMode) var renderingMode
    @Environment(\.colorScheme) var scheme
    let entry: TodayEntry
    let family: WidgetFamily

    var place: ContinueInfo? { entry.snapshot?.continue }
    var onPicture: Bool { renderingMode == .fullColor && SharedFile.picture(place?.scene, dark: scheme == .dark) != nil }
    var ink: Color { onPicture ? .white : .primary }
    var soft: Color { onPicture ? .white.opacity(0.78) : .secondary }
    var head: Color { onPicture ? .white.opacity(0.85) : entry.snapshot?.tint(scheme) ?? .bsAccent }
    var share: Double { place.map { Double($0.read) / Double(max(1, $0.total)) } ?? 0 }

    var body: some View {
        Group {
            if family == .accessoryRectangular { lockScreen } else { homeScreen }
        }
        .widgetURL(URL(string: place == nil ? "biblestudy-widget://open" : "biblestudy-widget://continue"))
    }

    var lockScreen: some View {
        VStack(alignment: .leading, spacing: 3) {
            if let place {
                Text(place.title).font(.caption).lineLimit(1)
                Text("\(place.book) \(String(place.chapter))").font(.headline).widgetAccentable().lineLimit(1).minimumScaleFactor(0.7)
                Bar(share: share, color: .primary, ground: .primary.opacity(0.25))
            } else {
                Text("BibleStudy").font(.headline).widgetAccentable()
                Text(openAppHint).font(.caption).lineLimit(2)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder var homeScreen: some View {
        VStack(alignment: .leading, spacing: 0) {
            Eyebrow(text: place?.title ?? continueReading, color: head)
            if let place {
                Spacer(minLength: 4)
                HStack(alignment: .bottom) {
                    VStack(alignment: .leading, spacing: -2) {
                        Text(place.book).font(.system(family == .systemMedium ? .title2 : .headline, design: .serif).weight(.semibold)).lineLimit(1).minimumScaleFactor(0.6)
                        Text(String(place.chapter)).font(.system(size: family == .systemMedium ? 50 : 44, weight: .semibold, design: .serif)).lineLimit(1)
                    }
                    .foregroundStyle(ink).shadow(color: .black.opacity(onPicture ? 0.35 : 0), radius: 3, y: 1)
                    .accessibilityElement(children: .combine)
                    Spacer(minLength: 0)
                    if family == .systemMedium {
                        Image(systemName: "arrow.right").font(.headline).foregroundStyle(ink).frame(width: 40, height: 40)
                            .background(ink.opacity(0.18), in: Circle()).padding(.bottom, 8).accessibilityHidden(true)
                    }
                }
                Bar(share: share, color: onPicture ? .white : Color(hex: place.color) ?? head, ground: ink.opacity(0.22)).padding(.bottom, 5)
                Text(family == .systemMedium ? place.line : "\(place.read) / \(place.total)").font(.caption2.weight(.medium)).foregroundStyle(soft).lineLimit(1).accessibilityLabel(place.line)
            } else {
                Text(entry.snapshot?.openHint ?? openAppHint).font(.callout).foregroundStyle(soft).padding(.top, 6)
                Spacer(minLength: 0)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }
}

struct ContinueWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "BibleStudyContinue", provider: TodayProvider()) { entry in
            Sized { ContinueView(entry: entry, family: $0) }.containerBackground(for: .widget) { SceneGround(scene: entry.snapshot?.continue?.scene) }
        }
        .configurationDisplayName(continueReading)
        .description(words("Opens the chapter where you stopped.", de: "Öffnet das Kapitel, bei dem du aufgehört hast.", es: "Abre el capítulo donde lo dejaste.",
                           fr: "Ouvre le chapitre où vous vous êtes arrêté.", ru: "Открывает главу, на которой вы остановились."))
        .supportedFamilies([.systemSmall, .systemMedium, .accessoryRectangular])
    }
}

// MARK: - Reading progress

let readingProgress = words("Reading progress", de: "Lesefortschritt", es: "Progreso de lectura", fr: "Progression de lecture", ru: "Прогресс чтения")

/// One of the last seven days.
struct ReadDay: Identifiable {
    let id: Int
    let letter: String
    let chapters: Int
    let today: Bool
}

struct ProgressRing: View {
    let share: Double
    let color: Color
    var width: CGFloat = 10
    let label: String
    var body: some View {
        ZStack {
            Circle().stroke(Color.primary.opacity(0.12), lineWidth: width)
            Circle().trim(from: 0, to: min(1, share)).stroke(color, style: StrokeStyle(lineWidth: width, lineCap: .round)).rotationEffect(.degrees(-90)).widgetAccentable()
            Text(label).font(.system(.title2, design: .rounded).weight(.bold)).lineLimit(1).minimumScaleFactor(0.5).padding(width + 4)
        }
        .padding(width / 2)
        .aspectRatio(1, contentMode: .fit)
    }
}

struct ProgressWidgetView: View {
    @Environment(\.colorScheme) var scheme
    let entry: TodayEntry
    let family: WidgetFamily

    var info: ProgressInfo? { entry.snapshot?.progress }
    var tint: Color { entry.snapshot?.tint(scheme) ?? .bsAccent }
    var share: Double { info.map { Double($0.read) / Double(max(1, $0.total)) } ?? 0 }
    /// "<1 %" for the first chapters: a zero would say that nothing was read.
    var percent: String {
        let p = Int(share * 100)   // never 100 before the last chapter
        return p == 0 && share > 0 ? "<1 %" : "\(p) %"
    }

    /// Counted from the day of this entry, so the days move on after midnight although the app was not opened.
    var week: [ReadDay] {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = .current
        cal.locale = Locale(identifier: entry.snapshot?.language ?? "en")
        let letters = cal.veryShortStandaloneWeekdaySymbols
        return (0..<7).map { i in
            let day = cal.date(byAdding: .day, value: i - 6, to: entry.date) ?? entry.date
            return ReadDay(id: i, letter: letters[cal.component(.weekday, from: day) - 1], chapters: info?.recent[TodayProvider.key(day)] ?? 0, today: i == 6)
        }
    }

    /// The days in a row, as long as they still count: the last one is today or yesterday.
    var streak: String? {
        guard let info, let text = info.streak, let until = info.streakUntil else { return nil }
        let yesterday = Calendar.current.date(byAdding: .day, value: -1, to: entry.date) ?? entry.date
        return until >= TodayProvider.key(yesterday) ? text : nil   // dates written year first compare like text
    }

    var body: some View {
        Group {
            if let info {
                switch family {
                case .accessoryCircular:
                    Gauge(value: min(1, share)) { Text(verbatim: "") } currentValueLabel: { Text(percent) }.gaugeStyle(.accessoryCircularCapacity).accessibilityLabel(info.line)
                case .systemMedium: medium(info)
                default: small(info)
                }
            } else if family == .accessoryCircular {
                ZStack { AccessoryWidgetBackground(); BibleStudyMark().padding(9).widgetAccentable() }
            } else {
                VStack(alignment: .leading, spacing: 6) {
                    Eyebrow(text: readingProgress, color: tint)
                    Text(entry.snapshot?.openHint ?? openAppHint).font(.callout).foregroundStyle(.secondary)
                    Spacer(minLength: 0)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            }
        }
        .widgetURL(URL(string: info == nil ? "biblestudy-widget://open" : "biblestudy-widget://stats"))
    }

    func small(_ info: ProgressInfo) -> some View {
        VStack(spacing: 8) {
            ProgressRing(share: share, color: tint, width: 11, label: percent)
            Text(streak ?? "\(info.read) / \(info.total)").font(.caption.weight(.semibold)).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.7)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    func medium(_ info: ProgressInfo) -> some View {
        HStack(spacing: 18) {
            ProgressRing(share: share, color: tint, width: 12, label: percent).frame(maxWidth: 116)
            VStack(alignment: .leading, spacing: 8) {
                Eyebrow(text: streak ?? info.weekTitle, color: tint)
                days
                Spacer(minLength: 0)
                testament(info.otTitle, info.otRead, info.otTotal)
                testament(info.ntTitle, info.ntRead, info.ntTotal)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .frame(maxHeight: .infinity)
    }

    /// A dot for each of the last seven days, filled when something was read.
    var days: some View {
        HStack(spacing: 0) {
            ForEach(week) { day in
                VStack(spacing: 3) {
                    ZStack {
                        Circle().fill(day.chapters > 0 ? tint : Color.primary.opacity(0.1)).widgetAccentable(day.chapters > 0)
                        if day.today && day.chapters == 0 { Circle().strokeBorder(tint, lineWidth: 1.5) }
                    }
                    .frame(width: 16, height: 16)
                    Text(day.letter).font(.system(size: 9, weight: day.today ? .bold : .medium)).foregroundStyle(day.today ? .primary : .secondary)
                }
                .frame(maxWidth: .infinity)
            }
        }
        .accessibilityHidden(true)
    }

    func testament(_ name: String, _ read: Int, _ total: Int) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            HStack {
                Text(name).lineLimit(1)
                Spacer(minLength: 4)
                Text("\(read) / \(total)").foregroundStyle(.secondary)
            }
            .font(.system(size: 10, weight: .medium))
            Bar(share: Double(read) / Double(max(1, total)), color: tint, height: 4)
        }
        .accessibilityElement(children: .combine)
    }
}

struct ProgressWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: "BibleStudyProgress", provider: TodayProvider()) { entry in
            Sized { ProgressWidgetView(entry: entry, family: $0) }.containerBackground(for: .widget) { Color.bsBackground }
        }
        .configurationDisplayName(readingProgress)
        .description(words("How much of the Bible you have read, and the last seven days.", de: "Wie viel der Bibel du gelesen hast, und die letzten sieben Tage.",
                           es: "Cuánto de la Biblia has leído y los últimos siete días.", fr: "Ce que vous avez lu de la Bible, et les sept derniers jours.",
                           ru: "Сколько из Библии вы прочитали и последние семь дней."))
        .supportedFamilies([.systemSmall, .systemMedium, .accessoryCircular])
    }
}
