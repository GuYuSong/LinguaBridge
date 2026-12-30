using System.Security.Cryptography;

namespace LinguaBridge;

/// <summary>
/// The few places in T3's interface that call bridge.js. They only fit one build of T3: every file is pinned by its
/// hash, and every edit has to match exactly once. The names inside the edits are those of T3's minified code.
/// </summary>
internal static class FrontendPatches
{
    internal const string SupportedVersion = "0.1.18";

    /// <summary>T3's icon set, which contains the 文/A symbol. It is used, not changed.</summary>
    const string Icons = "volume-x-BJF9bcPx.js", IconsHash = "3CBA845CB46222B07AE54B2C20F21C779AF8A1C4BA35B78202481772C8001D46";
    const string ImportBridge = "import * as CBTranslator from '../bridge.js';\n";
    const string ImportIcon = "import {r as CBLanguages} from './" + Icons + "';\n";

    sealed record Edit(string Anchor, string Replacement);

    sealed record PatchedFile(string Name, string Hash, string Imports, params Edit[] Edits);

    static Edit After(string anchor, string code) => new(anchor, anchor + code);
    static Edit Before(string anchor, string code) => new(anchor, code + anchor);
    static Edit Instead(string anchor, string code) => new(anchor, code);

    static readonly PatchedFile[] Files =
    [
        new("ownerWindow-yERPV0Qm.js", "2DC565745BB7A56081108171026219D25A3DC8F2B698C6C0DE3675C5F287744A", ImportBridge,
            // Prompts are translated before attachments are uploaded and before the composer is cleared, so a draft
            // survives a failed translation. The result is a new object, T3's own one stays as it is.
            After("N(`EnvironmentCommands.startThreadTurn`)(function*(e){",
                "e=yield*N1({try:signal=>CBTranslator.send(e,signal),catch:err=>err});"),
            After("N(`EnvironmentCommands.editQueuedRun`)(function*(e){",
                "e=yield*N1({try:signal=>CBTranslator.send(e,signal,true),catch:err=>err});"),
            After("N(`EnvironmentCommands.respondToThreadUserInput`)(function*(e){",
                "e=yield*N1({try:signal=>CBTranslator.answer(e,signal),catch:err=>err});"),
            // Providers with a logo of their own need no room for CA / CL initials.
            After("function emn(e,t){if(Cq(e.accentColor))return!0;",
                "if(CBTranslator.providerLogo(e))return!1;")),
        new("PierreEntryIcon-DWjsIoyw.js", "7280DD558F3F53BFB7DB113E6C8D9A465FA72607EA9EB56F34453215206A4032", ImportBridge,
            // The complete list of messages, before the timeline reduces it to the visible rows.
            Instead("function fY(e,t){let n=new Set,r=[]",
                "function fY(e,t){CBTranslator.link(e.visibleTurnItems);let n=new Set,r=[]"),
            After("S=!u&&e.showBadge&&c===`initials`",
                "&&!CBTranslator.providerLogo(e)"),
            Before("h?(0,X.jsx)(vpe,{className:U(",
                "CBTranslator.providerLogo(e)==='cage'?(0,X.jsx)('img',{src:'/cage-icon.png',alt:'',draggable:false,className:U('size-5 shrink-0 cb-cage-icon',o)}):")),
        new("ReadOnlyThreadTimeline-MHu2wcTA.js", "B051FF6D66C49688DB5C585B04FA919E60E89DA2860341D22C173B2BC5CCF8B0", ImportBridge + ImportIcon,
            // Only the rendered text changes. The messages themselves, replies to them and tool arguments stay as T3 has them.
            Instead("function bb(e){let t=(0,Q.c)(12),{row:n}=e,r=(0,$.use)(Nf)",
                "function bb(e){let t=(0,Q.c)(12),n=CBTranslator.useUser($,e.row),r=(0,$.use)(Nf)"),
            Instead("a=ho(n.message.streaming?r.threadRef:null,n.projectedItem?.item.id)??n.message.text,o=",
                "a=CBTranslator.useReply($,n,ho(n.message.streaming?r.threadRef:null,n.projectedItem?.item.id)??n.message.text),o="),
            Instead("className:f,children:[p,m,h,g,_,v]",
                "className:f,children:[p,m,h,g,_,(0,Z.jsx)(CBTranslator.Original,{react:$,Button:qr,Tooltip:ae,Icon:CBLanguages,message:i,item:r?.item}),v]"),
            Instead("(0,Z.jsx)(Qx,{message:i,showCopyButton:a,streaming:o})",
                "(0,Z.jsx)(CBTranslator.Copy,{react:$,message:i,item:r?.item,component:Qx,showCopyButton:a,streaming:o})"),
            // The last button below a question. The function for messages of scheduled tasks has a similar row without it.
            After("(0,Z.jsx)(D6,{text:be,label:a({$_hash:`1e4799a24780496c`,$_tree:`Copy prompt link`}),icon:kl,variant:`ghost`})",
                ",(0,Z.jsx)(CBTranslator.Sent,{react:$,Button:qr,Tooltip:ae,Icon:CBLanguages,message:n.message,item:n.projectedItem?.item})"),
            // The row of a question that the AI has asked.
            Instead("n=(0,Z.jsx)(V4,{...e})",
                "n=e.workEntry.itemType===`user_input_request`?(0,Z.jsx)(CBTranslator.InquiryRow,{react:$,component:V4,...e}):(0,Z.jsx)(V4,{...e})")),
        new("ChatView-C7QGXF8Z.js", "18134442AE2FE7A85BB198F8EA551EF8C585855C4947F87388FE001A596A278A", ImportBridge + ImportIcon,
            // The 文/A button in the composer.
            Instead("children:Td}),(0,$.jsxs)(SB,{compact:Fa,canOperateThread:o",
                "children:Td}),(0,$.jsx)(CBTranslator.Settings,{react:Z,Icon:CBLanguages,primary:mt,local:!Mf&&a===mt,thread:v,useAction:Jo,useValue:y,server:Xl}),(0,$.jsxs)(SB,{compact:Fa,canOperateThread:o"),
            // The card with a question of the AI, and the 文/A symbol in its title.
            Instead("(0,$.jsx)(SU,{prompt:p,",
                "(0,$.jsx)(CBTranslator.Inquiry,{react:Z,component:SU,prompt:p,"),
            Instead("className:`gap-0`,children:[pe,me,he]",
                "className:`gap-0`,children:[(0,$.jsx)(CBTranslator.InquiryOriginal,{react:Z,Button:_6.Dismiss,Icon:CBLanguages,thread:i?.threadId,id:n.requestId}),pe,me,he]"),
            // The next prompt that T3 suggests: the hint in the empty composer, and what Tab puts into it.
            Instead("{suggestion:Pu,dismiss:Fu}=jq(a,b,x)",
                "{suggestion:Pu,dismiss:Fu}=CBTranslator.useSuggestion(Z,v,jq(a,b,x))"),
            // T3 only stores what was sent. Where it puts a message back into the composer, the user gets their own words:
            // after "Edit from here", when a message in the queue is edited, and with the arrow keys.
            Instead("await Gm({message:C,environmentId:n,",
                "await Gm({message:CBTranslator.asWritten({threadId:e.id},C),environmentId:n,"),
            Instead("O=D?.queuedRuns??[],",
                "O=CBTranslator.useQueue(Z,r.threadId,D?.queuedRuns??[]),"),
            Before("return{entries:Wp(a.flatMap(",
                "let cbLoad=CBTranslator.unreadHistory(a);if(cbLoad)return{entries:[],earlier:{load:cbLoad}};"),
            Instead("e.projectedItem.item.ordinal>=o.ordinal)?[e.message]:[]",
                "e.projectedItem.item.ordinal>=o.ordinal)?[CBTranslator.asWritten(e.projectedItem?.item,e.message)]:[]"))
    ];

    /// <summary>
    /// T3 serves its bundled frontend and this one from the same addresses and without cache headers. After a switch,
    /// an open window can keep files it has already loaded, even through a forced reload. T3's files therefore keep
    /// their names and content, and the changed copies get names of their own.
    /// </summary>
    static string OwnName(PatchedFile file) => "linguabridge-" + file.Name;

    /// <summary>Creates all changed copies. Nothing has been written yet if any of them does not fit.</summary>
    internal static Dictionary<string, byte[]> Create(AsarArchive t3)
    {
        Verified(t3, Icons, IconsHash);
        return Files.ToDictionary(file => "assets/" + OwnName(file), file => TextFile.Utf8.GetBytes(file.Imports
            + file.Edits.Aggregate(TextFile.Utf8.GetString(Verified(t3, file.Name, file.Hash)), (text, edit) => Replace(text, edit.Anchor, edit.Replacement))));
    }

    static byte[] Verified(AsarArchive t3, string name, string hash)
    {
        var content = t3.Read("assets/" + name);
        return Convert.ToHexString(SHA256.HashData(content)) == hash ? content : throw new BridgeError("T3 客户端资源校验未通过，未采用不匹配的内容");
    }

    /// <summary>
    /// Redirects T3's requests for the changed files to our copies. The build in every address makes a window load the
    /// new files after an update. It also changes index.html, which T3 watches, so that an open window reloads by itself.
    /// </summary>
    internal static byte[] Page(AsarArchive t3, string build, IEnumerable<string> ownScripts)
    {
        var imports = Files.ToDictionary(file => "/assets/" + file.Name, file => $"/assets/{OwnName(file)}?v={build}");
        foreach (var script in ownScripts) imports["/" + script] = $"/{script}?v={build}";
        const string entry = "<script type=\"module\"";
        var page = TextFile.Utf8.GetString(t3.Read("index.html"));
        page = Replace(page, entry, "<script type=\"importmap\">" + Json.Write(new { imports }) + "</script>\n    " + entry);
        page = Replace(page, "</head>", $"<link rel=\"stylesheet\" href=\"/bridge.css?v={build}\">\n  </head>");
        return TextFile.Utf8.GetBytes(page);
    }

    static string Replace(string text, string anchor, string replacement)
    {
        var at = text.IndexOf(anchor, StringComparison.Ordinal);
        if (at < 0 || at != text.LastIndexOf(anchor, StringComparison.Ordinal)) throw new BridgeError("T3 前端结构不匹配，已停止生成");
        return string.Concat(text.AsSpan(0, at), replacement, text.AsSpan(at + anchor.Length));
    }
}
