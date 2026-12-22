// How the Live Activity "you are reading" looks: a card on the lock screen, and the chapter with the time in the Dynamic Island.
// Always light text on a dark ground, as iOS draws the island; the accent is the one chosen in the app (its version for dark grounds).

import ActivityKit
import SwiftUI
import WidgetKit

private extension ReadingAttributes.ContentState {
    var tint: Color {
        guard accent.count == 7, let n = UInt32(accent.dropFirst(), radix: 16) else { return Color(red: 0.49, green: 0.70, blue: 0.95) }
        return Color(red: Double(n >> 16 & 255) / 255, green: Double(n >> 8 & 255) / 255, blue: Double(n & 255) / 255)
    }
    /// The running clock ends by itself where iOS ends the activity.
    var clock: ClosedRange<Date> {
        let start = Date(timeIntervalSince1970: startedAt)
        return start...start.addingTimeInterval(8 * 3600)
    }
}

/// The time: a clock that iOS lets run by itself, or the minutes read so far.
private struct ReadTime: View {
    let state: ReadingAttributes.ContentState
    var body: some View {
        if state.running { Text(timerInterval: state.clock, countsDown: false, showsHours: true).monospacedDigit() }
        else { Text(state.minutes).monospacedDigit() }
    }
}

private struct BookBar: View {
    let state: ReadingAttributes.ContentState
    var body: some View {
        if !state.progressLabel.isEmpty {
            VStack(alignment: .leading, spacing: 5) {
                GeometryReader { box in
                    ZStack(alignment: .leading) {
                        Capsule().fill(.white.opacity(0.16))
                        Capsule().fill(state.tint).frame(width: state.progress > 0 ? max(5, box.size.width * min(1, state.progress)) : 0)
                    }
                }
                .frame(height: 5)
                Text(state.progressLabel).font(.caption2).foregroundStyle(.white.opacity(0.65)).lineLimit(1)
            }
            .accessibilityElement(children: .combine)
        }
    }
}

private struct Mark: View {
    let state: ReadingAttributes.ContentState
    let size: CGFloat
    var body: some View {
        BibleStudyMark().fill(state.tint).padding(size * 0.2)
            .frame(width: size, height: size)
            .background(state.tint.opacity(0.18), in: RoundedRectangle(cornerRadius: size * 0.28, style: .continuous))
            .accessibilityHidden(true)
    }
}

private struct LockScreenCard: View {
    let state: ReadingAttributes.ContentState
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 12) {
                Mark(state: state, size: 44)
                VStack(alignment: .leading, spacing: 1) {
                    Text(state.title).font(.system(.title3, design: .serif).weight(.semibold)).foregroundStyle(.white).lineLimit(1).minimumScaleFactor(0.75)
                    Text(state.status).font(.caption).foregroundStyle(.white.opacity(0.65)).lineLimit(1)
                }
                Spacer(minLength: 8)
                ReadTime(state: state).font(.system(.title2, design: .rounded).weight(.semibold)).foregroundStyle(state.tint)
                    .multilineTextAlignment(.trailing).lineLimit(1).frame(maxWidth: 110, alignment: .trailing)
            }
            BookBar(state: state)
        }
        .padding(16)
    }
}

struct ReadingActivity: Widget {
    static let open = URL(string: "biblestudy-widget://open")

    var body: some WidgetConfiguration {
        ActivityConfiguration(for: ReadingAttributes.self) { context in
            LockScreenCard(state: context.state)
                .activityBackgroundTint(Color(red: 0.06, green: 0.08, blue: 0.12).opacity(0.82))
                .activitySystemActionForegroundColor(.white)
                .widgetURL(Self.open)
        } dynamicIsland: { context in
            DynamicIsland {
                DynamicIslandExpandedRegion(.leading) { Mark(state: context.state, size: 40).padding(.leading, 4) }
                DynamicIslandExpandedRegion(.trailing) {
                    ReadTime(state: context.state).font(.system(.title3, design: .rounded).weight(.semibold)).foregroundStyle(context.state.tint)
                        .multilineTextAlignment(.trailing).lineLimit(1).frame(maxWidth: 90, maxHeight: .infinity, alignment: .trailing).padding(.trailing, 4)
                }
                DynamicIslandExpandedRegion(.center) {
                    VStack(spacing: 1) {
                        Text(context.state.title).font(.system(.headline, design: .serif)).lineLimit(1).minimumScaleFactor(0.7)
                        Text(context.state.status).font(.caption2).foregroundStyle(.secondary).lineLimit(1)
                    }
                }
                DynamicIslandExpandedRegion(.bottom) { BookBar(state: context.state).padding(.horizontal, 4).padding(.top, 4) }
            } compactLeading: {
                BibleStudyMark().fill(context.state.tint).frame(width: 20, height: 20).padding(.leading, 2).accessibilityLabel(context.state.title)
            } compactTrailing: {
                // (a clock takes all the width it can get: it is held to what "1:23:45" needs)
                ReadTime(state: context.state).font(.caption.weight(.semibold)).foregroundStyle(context.state.tint)
                    .multilineTextAlignment(.trailing).lineLimit(1).minimumScaleFactor(0.7).frame(maxWidth: 52, alignment: .trailing)
            } minimal: {
                BibleStudyMark().fill(context.state.tint).frame(width: 20, height: 20).accessibilityLabel(context.state.title)
            }
            .widgetURL(Self.open)
            .keylineTint(context.state.tint)
        }
    }
}
