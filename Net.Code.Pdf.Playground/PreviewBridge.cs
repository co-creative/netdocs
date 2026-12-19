using Microsoft.JSInterop;

namespace Net.Code.Pdf.Playground;

/// <summary>What the preview (<c>wwwroot/js/preview.js</c>) calls in .NET: a comment the user pinned.</summary>
public sealed class PreviewBridge(Func<string, Task> commentAdded)
{
    /// <summary>
    /// A pinned comment as JSON: <c>{ page, box: { x, y, width, height }, lines, dataPaths, text }</c> (the box in
    /// points from the top-left corner of the page).
    /// </summary>
    [JSInvokable]
    public Task AddComment(string comment) => commentAdded(comment);
}
