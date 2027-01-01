// All widgets of the extension, in the order in which iOS offers them. (A file of its own: Preview/render.swift draws the widgets without it.)

import SwiftUI
import WidgetKit

@main
struct BibleStudyWidgets: WidgetBundle {
    var body: some Widget {
        TodayWidget()
        ContinueWidget()
        ProgressWidget()
        LauncherWidget()
        ReadingActivity()
    }
}
