// The Live Activity for the app itself. ActivityKit can only be reached from Swift, the app is written in C#: this small library is put into the
// app's Frameworks folder and called through plain C functions (src/BibleStudy.App/Mobile/IosLiveActivity.cs).

import ActivityKit
import Foundation
import WidgetKit

@available(iOS 17.0, *)
private enum Live {
    static var current: Activity<ReadingAttributes>?
    /// Each change waits for the one before it, so an older state never overtakes a newer one.
    static var last: Task<Void, Never>?

    static func after(_ work: @escaping @Sendable () async -> Void) {
        let before = last
        last = Task.detached { await before?.value; await work() }
    }

    static func show(_ state: ReadingAttributes.ContentState) -> Int32 {
        guard ActivityAuthorizationInfo().areActivitiesEnabled else { return 2 }
        let content = ActivityContent(state: state, staleDate: nil)
        if let activity = current {
            guard activity.activityState == .active || activity.activityState == .stale else { current = nil; return 3 }   // swiped away, or ended by iOS
            after { await activity.update(content) }
            return 0
        }
        do {
            current = try Activity.request(attributes: ReadingAttributes(), content: content, pushType: nil)
            return 0
        } catch {
            NSLog("[live] %@", String(describing: error))
            return 4
        }
    }

    static func end() {
        current = nil
        let all = Activity<ReadingAttributes>.activities   // also one from an earlier run of the app
        after { for activity in all { await activity.end(nil, dismissalPolicy: .immediate) } }
    }
}

private final class Done: @unchecked Sendable { let signal = DispatchSemaphore(value: 0) }

/// 1 = the person allows Live Activities for this app.
@_cdecl("bs_live_available")
public func bsLiveAvailable() -> Int32 {
    guard #available(iOS 17.0, *) else { return 0 }
    return ActivityAuthorizationInfo().areActivitiesEnabled ? 1 : 0
}

/// Starts the activity or changes it. 0 = done, 1 = not understood or iOS too old, 2 = not allowed, 3 = swiped away, 4 = iOS refused it.
/// Called from the main thread only.
@_cdecl("bs_live_show")
public func bsLiveShow(_ json: UnsafePointer<CChar>) -> Int32 {
    guard #available(iOS 17.0, *),
          let state = try? JSONDecoder().decode(ReadingAttributes.ContentState.self, from: Data(String(cString: json).utf8)) else { return 1 }
    return Live.show(state)
}

@_cdecl("bs_live_end")
public func bsLiveEnd() {
    if #available(iOS 17.0, *) { Live.end() }
}

/// The app is being closed: waits until iOS has taken the activity away, two seconds at most. Called from the main thread only.
@_cdecl("bs_live_end_now")
public func bsLiveEndNow() {
    guard #available(iOS 17.0, *) else { return }
    Live.end()
    let done = Done()
    Live.after { done.signal.signal() }
    _ = done.signal.wait(timeout: .now() + 2)
}

/// The file of the widgets is new: iOS asks them again.
@_cdecl("bs_widgets_reload")
public func bsWidgetsReload() {
    WidgetCenter.shared.reloadAllTimelines()
}
