// What the Live Activity "you are reading" shows. This file belongs to both sides: the app starts the activity with it (LiveBridge.swift), the
// widget extension draws it (ReadingActivityView.swift). iOS matches the two by the name of the type and hands the state over by itself.

import ActivityKit

@available(iOS 17.0, *)
struct ReadingAttributes: ActivityAttributes {
    /// The names are those of the record LiveState in MainWindow.LiveReading.cs; the texts come in the language of the app.
    struct ContentState: Codable, Hashable {
        var title: String          // "John 3"
        var status: String         // "You are reading"
        var running: Bool          // the clock runs, else the minutes read so far are shown
        var startedAt: Double      // seconds since 1970
        var minutes: String        // "12 min"
        var progress: Double       // 0…1, the chapters of the book that are read
        var progressLabel: String  // "5 of 21 chapters read", empty when unknown
        var accent: String         // "#7DB2F2"
    }
}
