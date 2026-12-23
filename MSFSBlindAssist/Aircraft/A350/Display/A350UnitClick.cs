using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>A click or drag into a display unit's Coherent view, from a point in a display's own coordinates.</summary>
public static class A350UnitClick
{
    private const int DragStepMs = 40, DragSteps = 8;

    /// <summary>A display's own point as its unit view's point: own * scale + origin (the origin and scale the draw recorded in
    /// <paramref name="shown"/>). The view's size plays no part: measured 2026-12-19, the same rule landed three clicks in a view whose
    /// instrument element is 1638 wide and in one whose element is 1644 wide, so <see cref="A350UnitView.Width"/> and
    /// <see cref="A350UnitView.Height"/> are not used.</summary>
    public static (float X, float Y) ToView(A350ShownDisplay shown, A350UnitView view, float x, float y) =>
        (x * shown.Scale + shown.OriginX, y * shown.Scale + shown.OriginY);

    /// <summary>The page's DU_A350 instrument is looked up by its guid among the page's wasm-instrument elements: a page whose
    /// unit instrument has another guid (the sim rebuilt the view) answers 'moved' and nothing is clicked.</summary>
    private static string Guard(int guid) =>
        "var e=null,l=document.querySelectorAll('wasm-instrument');" + A350UnitViews.PickUnitInstrument +
        $"if(!e||e.getAttribute('guid')!=='{guid}')return 'moved';";

    private static string N(float v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>Clicks a point of a unit view through the Coherent debugger (<see cref="ClickJs"/>): "ok", "moved" (the view holds
    /// another guid now, nothing clicked), or an empty text when the debugger did not answer. Sim-facing.</summary>
    public static async Task<string> SendAsync(A350UnitView view, float x, float y, CancellationToken ct = default)
    {
        // In its turn at the views (A350UnitViews.Gate): never while the crash window's poll holds this view's socket.
        try { return await A350UnitViews.InTurnAsync(c => MSFSBlindAssist.SimConnect.CoherentEvalClient.EvalAsync(view.Title, ClickJs(view.Guid, x, y), c), ct).ConfigureAwait(false) ?? ""; }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            MSFSBlindAssist.Utils.Logging.Log.Debug("A350Display", "Unit click: the Coherent debugger did not answer: " + ex.Message);
            return "";
        }
    }

    /// <summary>Moves, presses, and 120 ms later releases and clicks at a point of the unit view, as the MFD's click was sent.</summary>
    public static string ClickJs(int guid, float x, float y)
    {
        string at = $"{guid},{N(x)},{N(y)},0";
        return "(function(){" + Guard(guid) +
               $"Coherent.call('WASM_MOUSE_MOVE',{at});Coherent.call('WASM_MOUSE_DOWN',{at});" +
               $"setTimeout(function(){{Coherent.call('WASM_MOUSE_UP',{at});Coherent.call('WASM_CLICK',{at});}},120);return 'ok'}})()";
    }

    /// <summary>Presses at the first point, moves to the second in steps and releases there, the ND's drag (no click at the end).</summary>
    public static string DragJs(int guid, float x0, float y0, float x1, float y1) =>
        "(function(){" + Guard(guid) +
        $"var g={guid},x0={N(x0)},y0={N(y0)},x1={N(x1)},y1={N(y1)},n={DragSteps},i=0;" +
        "Coherent.call('WASM_MOUSE_MOVE',g,x0,y0,0);Coherent.call('WASM_MOUSE_DOWN',g,x0,y0,0);" +
        "function s(){i++;var x=x0+(x1-x0)*i/n,y=y0+(y1-y0)*i/n;Coherent.call('WASM_MOUSE_MOVE',g,x,y,0);" +
        $"if(i<n)setTimeout(s,{DragStepMs});else setTimeout(function(){{Coherent.call('WASM_MOUSE_UP',g,x1,y1,0);}},{DragStepMs});}}" +
        $"setTimeout(s,{DragStepMs});return 'ok'}})()";
}
