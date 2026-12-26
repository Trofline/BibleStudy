// The AI built into the iPhone (Apple Intelligence) for the app itself. Apple offers its language model to Swift only, the app is written in C#:
// this small library is put into the app's Frameworks folder and called through plain C functions (src/BibleStudy.App/Mobile/IosDeviceAi.cs).
// Everything runs on the phone. The app asks again and again how far the answer is (bs_ai_read): no call goes from here into the app.

import Foundation
#if canImport(FoundationModels)
import FoundationModels
#endif

private struct Turn: Decodable { let q: String; let a: String }
private struct Ask: Decodable { let instructions: String; let history: [Turn]; let prompt: String; let maxTokens: Int }

/// How an answer stands. The numbers are known to IosDeviceAi.cs.
private enum Stand {
    static let running: Int32 = 0, done: Int32 = 1, refused: Int32 = 2, tooLong: Int32 = 3, language: Int32 = 4, busy: Int32 = 5, notReady: Int32 = 6, failed: Int32 = 9
}

/// The answers that are being written, by number. Asked from the app's thread, written from the model's: hence the lock.
private final class Answers: @unchecked Sendable {
    struct Entry { var text = ""; var stand = Stand.running; var task: Task<Void, Never>? }
    static let shared = Answers()
    private let lock = NSLock()
    private var entries: [Int32: Entry] = [:]
    private var last: Int32 = 0

    func new() -> Int32 { lock.withLock { last += 1; entries[last] = Entry(); return last } }
    func set(_ id: Int32, text: String) { lock.withLock { entries[id]?.text = text } }
    func set(_ id: Int32, stand: Int32, note: String = "") { lock.withLock { entries[id]?.stand = stand; if !note.isEmpty { entries[id]?.text = note } } }
    func set(_ id: Int32, task: Task<Void, Never>) { lock.withLock { entries[id]?.task = task } }
    func get(_ id: Int32) -> Entry? { lock.withLock { entries[id] } }
    func remove(_ id: Int32) { lock.withLock { entries.removeValue(forKey: id) }?.task?.cancel() }
}

#if canImport(FoundationModels)
@available(iOS 26.0, *)
private enum PhoneModel {
    /// The Bible speaks of war, blood and sin: with the ordinary guardrails many passages are refused. These are Apple's own milder ones for
    /// working with a given text; the model still refuses what it finds harmful.
    static let model = SystemLanguageModel(guardrails: .permissiveContentTransformations)

    static func write(_ ask: Ask, to id: Int32) async {
        do {
            var entries: [Transcript.Entry] = [.instructions(Transcript.Instructions(segments: [.text(Transcript.TextSegment(content: ask.instructions))], toolDefinitions: []))]
            for turn in ask.history {
                entries.append(.prompt(Transcript.Prompt(segments: [.text(Transcript.TextSegment(content: turn.q))])))
                entries.append(.response(Transcript.Response(assetIDs: [], segments: [.text(Transcript.TextSegment(content: turn.a))])))
            }
            let session = LanguageModelSession(model: model, transcript: Transcript(entries: entries))
            for try await part in session.streamResponse(to: ask.prompt, options: GenerationOptions(maximumResponseTokens: ask.maxTokens)) {
                Answers.shared.set(id, text: part.content)
            }
            Answers.shared.set(id, stand: Stand.done)
        } catch {
            NSLog("[ai] %@", String(describing: error))
            Answers.shared.set(id, stand: stand(of: error), note: error.localizedDescription)
        }
    }

    static func stand(of error: Error) -> Int32 {
        if let e = error as? LanguageModelSession.GenerationError {
            switch e {
            case .guardrailViolation, .refusal: return Stand.refused
            case .exceededContextWindowSize: return Stand.tooLong
            case .unsupportedLanguageOrLocale: return Stand.language
            case .rateLimited, .concurrentRequests: return Stand.busy
            case .assetsUnavailable: return Stand.notReady
            default: break
            }
        }
        // iOS 27 has new errors for the same cases, which the Xcode of this build does not know yet: told by their names
        let name = String(describing: error).lowercased()
        if name.contains("guardrail") || name.contains("refusal") { return Stand.refused }
        if name.contains("contextsize") || name.contains("contextwindow") { return Stand.tooLong }
        if name.contains("unsupportedlanguage") { return Stand.language }
        if name.contains("ratelimited") || name.contains("concurrentrequests") { return Stand.busy }
        if name.contains("assetsunavailable") { return Stand.notReady }
        return Stand.failed
    }
}
#endif

/// 0 = this iPhone has none (or an iOS before 26), 1 = Apple Intelligence is switched off, 2 = iOS is still loading it, 3 = ready.
@_cdecl("bs_ai_state")
public func bsAiState() -> Int32 {
    #if canImport(FoundationModels)
    guard #available(iOS 26.0, *) else { return 0 }
    switch PhoneModel.model.availability {
    case .available: return 3
    case .unavailable(.appleIntelligenceNotEnabled): return 1
    case .unavailable(.modelNotReady): return 2
    default: return 0
    }
    #else
    return 0
    #endif
}

/// How many tokens the model reads and writes in one conversation.
@_cdecl("bs_ai_context")
public func bsAiContext() -> Int32 {
    #if canImport(FoundationModels)
    if #available(iOS 26.4, *) { return Int32(PhoneModel.model.contextSize) }
    #endif
    return 4096
}

/// 1 = the model speaks this language ("de", "en" …).
@_cdecl("bs_ai_speaks")
public func bsAiSpeaks(_ code: UnsafePointer<CChar>) -> Int32 {
    #if canImport(FoundationModels)
    if #available(iOS 26.0, *) {
        let wanted = String(cString: code)
        return PhoneModel.model.supportedLanguages.contains { $0.languageCode?.identifier == wanted } ? 1 : 0
    }
    #endif
    return 0
}

/// Starts an answer and returns its number, 0 when the question was not understood or there is no model.
@_cdecl("bs_ai_ask")
public func bsAiAsk(_ json: UnsafePointer<CChar>) -> Int32 {
    #if canImport(FoundationModels)
    guard #available(iOS 26.0, *), let ask = try? JSONDecoder().decode(Ask.self, from: Data(String(cString: json).utf8)) else { return 0 }
    let id = Answers.shared.new()
    Answers.shared.set(id, task: Task.detached(priority: .userInitiated) { await PhoneModel.write(ask, to: id) })
    return id
    #else
    return 0
    #endif
}

/// The answer so far, or the reason in Apple's words when it failed. The text belongs to the caller (bs_ai_free).
@_cdecl("bs_ai_read")
public func bsAiRead(_ id: Int32, _ stand: UnsafeMutablePointer<Int32>) -> UnsafeMutablePointer<CChar>? {
    guard let entry = Answers.shared.get(id) else { stand.pointee = Stand.failed; return nil }
    stand.pointee = entry.stand
    return strdup(entry.text)
}

@_cdecl("bs_ai_free")
public func bsAiFree(_ text: UnsafeMutablePointer<CChar>?) { free(text) }

/// The app needs this answer no longer: it is stopped if it still runs, and forgotten.
@_cdecl("bs_ai_end")
public func bsAiEnd(_ id: Int32) { Answers.shared.remove(id) }
