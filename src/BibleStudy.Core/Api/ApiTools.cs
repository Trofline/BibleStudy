using System.Text.Json.Nodes;

namespace BibleStudy.Core.Api;

/// <summary>One argument of a tool. Type is string, integer, boolean, string[], object or object[].</summary>
public sealed record ApiParam(string Name, string Type, string Description = "", bool Required = false);

/// <summary>
/// One tool of the program's interface. The same list drives the local HTTP API (REST and OpenAPI), the MCP server for AI clients
/// (Claude Code, Gemini CLI, Codex) and the plugin calls. ReadOnly tools change nothing; Ai = false keeps a tool out of the MCP server
/// (dialogs and helpers meant for plugins and other programs).
/// </summary>
public sealed record ApiTool(string Name, string Group, string Description, ApiParam[] Params, bool ReadOnly = false, bool Ai = true);

/// <summary>
/// The catalog of every tool of the local interface. This file is also compiled into BibleStudy.Mcp (linked), so it must not use
/// anything else from Core. A tool listed here must be handled by MainWindow.RunToolAsync (a test checks this).
/// </summary>
public static class ApiTools
{
    public const int Version = 1;

    const string Tr = "Translation id (e.g. deu_elbbk, eng_kjv) or short name; default: the translation shown in the app.";
    const string Bk = "Book: USFM id (GEN, JHN, 1CO …) or a book name of the translation (see list_books).";

    static ApiParam S(string name, string description = "", bool required = false) => new(name, "string", description, required);
    static ApiParam I(string name, string description = "", bool required = false) => new(name, "integer", description, required);
    static ApiParam B(string name, string description = "", bool required = false) => new(name, "boolean", description, required);
    static ApiParam A(string name, string description = "", bool required = false) => new(name, "string[]", description, required);
    static ApiParam O(string name, string description = "", bool required = false) => new(name, "object[]", description, required);
    static ApiParam Book(bool required = true) => S("book", Bk, required);
    static ApiParam Chapter(bool required = true) => I("chapter", "Chapter number.", required);
    static ApiParam Translation => S("translation", Tr);

    public static readonly ApiTool[] All =
    [
        // ---- reading --------------------------------------------------------------------------------------------------------
        new("get_app_state", "Reading", "What the app currently shows: translation, book, chapter, selected verse, vault, open parallel translations.", [], ReadOnly: true),
        new("list_translations", "Reading", "Available Bible translations with language and license. Without a language: the languages and how many translations each has.",
            [S("language", "Language name or code to filter by (e.g. German, English, Greek, de).")], ReadOnly: true),
        new("list_books", "Reading", "Books of a translation with id, name and number of chapters.", [Translation], ReadOnly: true),
        new("get_passage", "Reading", "Reads verses of one chapter. Omit verse_from/verse_to for the whole chapter. Includes footnotes. Always quote Scripture from this tool, not from memory.",
            [Book(), Chapter(), I("verse_from", "First verse (optional)."), I("verse_to", "Last verse (optional)."), Translation], ReadOnly: true),
        new("search_text", "Reading", "Full-text search in a translation (all words must occur; word prefixes match). The first search in a translation downloads and indexes it, which can take a few seconds.",
            [S("query", "Words to search for.", true), Translation, I("limit", "Max results (default 30).")], ReadOnly: true),
        new("get_cross_references", "Reading", "Cross references of a verse (OpenBible.info), best first, with the verse text.",
            [Book(), Chapter(), I("verse", "Verse number.", true), I("limit", "Max results (default 15)."), Translation], ReadOnly: true),
        new("get_strongs", "Reading", "Strong's dictionary entry (Hebrew/Greek original word, transliteration, meaning, KJV usage).",
            [S("id", "Strong's number, e.g. G3056 or H7225.", true)], ReadOnly: true),
        new("get_word_occurrences", "Reading", "All places where a Strong's number occurs in a translation that has Strong's tags (e.g. eng_kjv). Needs the concordance of that translation (built once in the app).",
            [S("strongs_id", "Strong's number, e.g. G3056.", true), Translation, I("limit", "Max results.")], ReadOnly: true),
        new("get_interlinear", "Reading", "The original text of one verse word by word: Hebrew/Aramaic (Old Testament) or Greek (New Testament) with transliteration, English meaning, Strong's number and grammar. Use it to check how a translation renders the original.",
            [Book(), Chapter(), I("verse", "Verse number.", true)], ReadOnly: true),
        new("get_chapter_strongs", "Reading", "The words of a chapter in order with their Strong's numbers (where the translation has them) and the plain verse text.",
            [Translation, Book(), Chapter()], ReadOnly: true),

        // ---- analyses -------------------------------------------------------------------------------------------------------
        new("get_word_stats", "Analysis", "Statistics of a Strong's number: how often it occurs, in how many verses, per book, and how the KJV renders it (with counts). Use it for questions like how often a word occurs.",
            [S("strongs_id", "Strong's number, e.g. G3056 or H4325.", true)], ReadOnly: true),
        new("get_sentence_diagram", "Analysis", "The sentence structure of the original text (Hebrew or Greek) of a verse: words with meaning, and per clause subject, verb, object, complement and modifiers. Omit verse for the whole chapter (first 12 sentences).",
            [Book(), Chapter(), I("verse", "Verse number (optional).")], ReadOnly: true),
        new("get_pericope_analysis", "Analysis", "Numbers for a passage in the original text: word classes, verb forms, key words, clauses and sentences, rhythm of the verses and how clauses are joined. Omit the verses for the whole chapter.",
            [Book(), Chapter(), I("verse_from", "First verse (optional)."), I("verse_to", "Last verse (optional).")], ReadOnly: true),
        new("get_study_history", "Analysis", "The user's reading history: chapters read, streak, chapters per day and week, the most recently read chapters, and how many marks, notes and documents exist.", [], ReadOnly: true),

        // ---- knowledge base -------------------------------------------------------------------------------------------------
        new("list_documents", "Documents", "Documents of the user's knowledge base (own notes and linked files) in the active vault; optional text query (title, body, tags) or tag.",
            [S("query", "Text to look for in title, body and tags."), S("tag", "Only documents with this tag.")], ReadOnly: true),
        new("get_document", "Documents", "A document with its full text, the verses it mentions and the documents it links to ([[Title]]). Give id or title.",
            [I("id", "Document id from list_documents."), S("title", "Document title.")], ReadOnly: true),
        new("create_document", "Documents", "Creates a note in the knowledge base. In the text, verse references like \"Joh 3,16\" become links and [[Other title]] links to another document.",
            [S("title", "Title (must be new).", true), S("body", "Text (Markdown).", true), A("tags", "Tags."), S("path", "Linked file on disk (optional)."), S("folder", "Folder name; created if missing.")]),
        new("update_document", "Documents", "Changes title, text, tags or folder of a document (id from list_documents). Only given fields change.",
            [I("id", "Document id.", true), S("title"), S("body"), A("tags"), S("folder", "Folder name; created if missing.")]),
        new("delete_document", "Documents", "Moves a document to the trash of the vault (the user can restore it there).", [I("id", "Document id.", true)]),

        // ---- controlling the app --------------------------------------------------------------------------------------------
        new("navigate", "App", "Shows a chapter (and highlights a verse) in the app.", [Book(), Chapter(), I("verse", "Verse to highlight (optional).")]),
        new("set_translation", "App", "Switches the translation shown in the app.", [S("translation", Tr, true)]),
        new("list_tabs", "App", "The workspaces and tabs of the app (e.g. Original: Grundtext, Strong-Wörterbuch; Studium: Perikope, Satzdiagramm, Analyse). Use these names with open_workspace and show_tab.", [], ReadOnly: true),
        new("open_workspace", "App", "Opens a workspace of the app (a group of tabs) so the user sees it, e.g. Studium, Original, Planen, Dokumente.", [S("name", "Workspace name from list_tabs.", true)]),
        new("show_tab", "App", "Shows one tab of the app (names from list_tabs), optionally after going to a verse, e.g. the Satzdiagramm tab for John 3:16.",
            [S("name", "Tab name from list_tabs.", true), Book(false), Chapter(false), I("verse")]),
        new("show_word_chart", "App", "Opens the picture of where a Strong's number occurs (bars per book and how the KJV renders it) in a window for the user.",
            [S("strongs_id", "Strong's number, e.g. G3056 or H4325.", true)]),
        new("list_vaults", "App", "The user's vaults (separate collections of marks, notes and documents) and which one is active.", [], ReadOnly: true),
        new("switch_vault", "App", "Makes another existing vault the active one.", [S("name", "Vault name from list_vaults.", true)]),
        new("show_window", "App", "Brings the program window to the front (also out of the tray).", [], Ai: false),
        new("hide_window", "App", "Hides the program window (it keeps running in the tray).", [], Ai: false),
        new("ui_message", "App", "Shows a message to the user and waits until it is closed. Answer: {\"button\": index of the pressed button}.",
            [S("title"), S("text", "", true), A("buttons", "Button labels (default OK).")], Ai: false),
        new("ui_choose", "App", "Lets the user pick one of several options. Answer: {\"id\": the chosen id, or null if cancelled}.",
            [S("title"), S("text"), O("options", "List of {\"id\", \"label\"}.", true), S("ok", "Label of the OK button."), S("cancel", "Label of the cancel button.")], Ai: false),
        new("ui_status", "App", "Shows a text in the status bar (e.g. progress).", [S("text", "", true)], Ai: false),

        // ---- personal data (the active vault) -------------------------------------------------------------------------------
        new("list_marks", "Vault", "Highlights and saved verses of the active vault, optionally filtered by folder name or tag.", [S("folder"), S("tag")], ReadOnly: true),
        new("add_mark", "Vault", "Highlights a verse, or only the words in `text` (must occur in the verse), with a color, optional note, tags and folder. The book name is added as a tag when the user enabled that.",
            [Book(), Chapter(), I("verse", "Verse number.", true), S("text", "Words inside the verse to highlight; omit for the whole verse."),
             S("color", "Color as #RRGGBB; default: the user's default color."), S("note"), A("tags", "Tags."), S("folder", "Folder name; created if missing.")]),
        new("update_mark", "Vault", "Changes color, note, tags or folder of a mark (id from list_marks). Only given fields change.",
            [I("id", "Mark id.", true), S("color"), S("note"), A("tags"), S("folder")]),
        new("delete_mark", "Vault", "Moves a mark to the trash (id from list_marks).", [I("id", "Mark id.", true)]),
        new("list_folders", "Vault", "Folders of the active vault.", [], ReadOnly: true),
        new("create_folder", "Vault", "Creates a folder in the active vault (or returns the one with that name).", [S("name", "", true)]),
        new("rename_folder", "Vault", "Renames a folder (id from list_folders).", [I("id", "Folder id.", true), S("name", "New name.", true)]),
        new("delete_folder", "Vault", "Moves a folder to the trash of the vault; what lay in it stays, without the folder (the user can restore it).", [I("id", "Folder id.", true)]),
        new("get_notes", "Vault", "All verse notes of the active vault.", [], ReadOnly: true),
        new("set_note", "Vault", "Sets the note of a verse; empty text deletes it.", [Book(), Chapter(), I("verse", "Verse number.", true), S("text", "", true)]),
        new("queue_add", "Vault", "Adds verses to the user's queue (to walk through one after another). References look like \"JHN 3:16\" or \"ROM 5:8\".",
            [A("references", "Verse references.", true)]),
        new("queue_list", "Vault", "The user's queue.", [], ReadOnly: true),
        new("queue_remove", "Vault", "Removes an entry from the queue (id from queue_list).", [I("id", "Queue entry id.", true)]),
        new("todo_add", "Vault", "Adds a to-do, optionally linked to a verse.", [S("text", "", true), Book(false), Chapter(false), I("verse")]),
        new("todo_list", "Vault", "The user's to-dos.", [], ReadOnly: true),
        new("todo_set_done", "Vault", "Ticks a to-do off (or on again).", [I("id", "To-do id from todo_list.", true), B("done", "true = done (default), false = open again.")]),
        new("todo_delete", "Vault", "Deletes a to-do with its sub-items.", [I("id", "To-do id.", true)]),
        new("mark_chapter_read", "Vault", "Marks a chapter as read (or unread).", [Book(), Chapter(), B("read", "true = read (default), false = unread.")]),

        // ---- import and Strong's numbers for other translations -------------------------------------------------------------
        new("import_bible", "Import", "Imports a Bible from a file on this computer (USFM, OSIS, Zefania, USX, text, PDF …).",
            [S("path", "Full path of the file.", true), S("language", "Language code of the text (default de).")], Ai: false),
        new("set_strongs_overlay", "Import", "Adds estimated Strong's numbers to a translation that has none. Word position = index in the words list of get_chapter_strongs. Kept apart from the text until commit_strongs_overlay.",
            [Translation, S("reference", "Translation the numbers were taken from."), Book(), Chapter(), O("verses", "List of {\"number\": verse, \"tags\": {\"<word position>\": [\"G2316\"]}}.", true)], Ai: false),
        new("commit_strongs_overlay", "Import", "Writes the added numbers to disk and redraws the text. Without translation: all.", [Translation], Ai: false),
        new("remove_strongs_overlay", "Import", "Removes the added numbers of a translation.", [S("translation", Tr, true)], Ai: false),
        new("list_strongs_overlays", "Import", "Translations with added (estimated) Strong's numbers.", [], ReadOnly: true, Ai: false),
    ];

    public static ApiTool? Find(string name) => All.FirstOrDefault(t => t.Name == name);

    /// <summary>JSON schema of the arguments (for MCP inputSchema and OpenAPI request bodies).</summary>
    public static JsonObject InputSchema(ApiTool tool)
    {
        var props = new JsonObject();
        foreach (var p in tool.Params)
        {
            var schema = TypeSchema(p.Type);
            if (p.Description.Length > 0) schema["description"] = p.Description;
            props[p.Name] = schema;
        }
        var result = new JsonObject { ["type"] = "object", ["properties"] = props };
        var required = tool.Params.Where(p => p.Required).Select(p => (JsonNode)p.Name).ToArray();
        if (required.Length > 0) result["required"] = new JsonArray(required);
        return result;
    }

    static JsonObject TypeSchema(string type) => type switch
    {
        "string[]" => new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
        "object[]" => new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "object" } },
        _ => new JsonObject { ["type"] = type },
    };

    /// <summary>OpenAPI 3.1 description of the REST interface (POST /api/{tool}, read-only tools also as GET with query parameters).</summary>
    public static JsonObject OpenApi(string serverUrl, string appVersion)
    {
        var paths = new JsonObject();
        foreach (var t in All)
        {
            var op = new JsonObject
            {
                ["operationId"] = t.Name, ["summary"] = t.Description, ["tags"] = new JsonArray(t.Group),
                ["requestBody"] = new JsonObject
                {
                    ["required"] = t.Params.Any(p => p.Required),
                    ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = InputSchema(t) } },
                },
                ["responses"] = Responses(),
            };
            var item = new JsonObject { ["post"] = op };
            if (t.ReadOnly && t.Params.All(p => p.Type is "string" or "integer" or "boolean"))
                item["get"] = new JsonObject
                {
                    ["operationId"] = t.Name + "_get", ["summary"] = t.Description, ["tags"] = new JsonArray(t.Group),
                    ["parameters"] = new JsonArray(t.Params.Select(p => (JsonNode)new JsonObject
                    {
                        ["name"] = p.Name, ["in"] = "query", ["required"] = p.Required, ["description"] = p.Description, ["schema"] = TypeSchema(p.Type),
                    }).ToArray()),
                    ["responses"] = Responses(),
                };
            paths["/api/" + t.Name] = item;
        }
        paths["/api/tools"] = new JsonObject { ["get"] = new JsonObject { ["operationId"] = "list_tools", ["summary"] = "This list of tools with their arguments.", ["responses"] = Responses() } };
        return new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject
            {
                ["title"] = "BibleStudy local API", ["version"] = $"{Version}.0 (app {appVersion})",
                ["description"] = "Reads the Bible and the user's study data of a running BibleStudy app and controls it. Only reachable on this computer (127.0.0.1). " +
                                  "Every request needs the token from control.json, as header 'Authorization: Bearer <token>' or 'X-Token: <token>'. Errors come as {\"error\": \"…\"}.",
            },
            ["servers"] = new JsonArray(new JsonObject { ["url"] = serverUrl }),
            ["components"] = new JsonObject
            {
                ["securitySchemes"] = new JsonObject { ["token"] = new JsonObject { ["type"] = "http", ["scheme"] = "bearer" } },
            },
            ["security"] = new JsonArray(new JsonObject { ["token"] = new JsonArray() }),
            ["paths"] = paths,
        };
    }

    static JsonObject Responses() => new()
    {
        ["200"] = new JsonObject { ["description"] = "Result as JSON.", ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = new JsonObject { ["type"] = "object" } } } },
        ["400"] = new JsonObject { ["description"] = "The tool reported an error: {\"error\": \"…\"}." },
        ["401"] = new JsonObject { ["description"] = "Token missing or wrong." },
    };

    /// <summary>The catalog as plain JSON (GET /api/tools).</summary>
    public static JsonObject ToJson() => new()
    {
        ["version"] = Version,
        ["tools"] = new JsonArray(All.Select(t => (JsonNode)new JsonObject
        {
            ["name"] = t.Name, ["group"] = t.Group, ["description"] = t.Description, ["readOnly"] = t.ReadOnly, ["ai"] = t.Ai, ["input"] = InputSchema(t),
        }).ToArray()),
    };
}
