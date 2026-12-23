namespace InkboundAccess.Combat
{
    /// <summary>Pending read requests, including their cursor revision and scanner identity.</summary>
    internal sealed class BindingReadState
    {
        internal bool HoverDetailed;
        internal int SpokenRevision = -1;
        internal int OutcomeRevision = -1;
        internal bool Requested;
        internal string ScannerReadout;
        internal string ScannerIndex;
        internal int? ScannerTargetId;
        internal BindingAim PreviewAim;
        internal bool PreviewDetailed;
        internal bool RequestedPreviewDetailed;
        internal bool OutcomeDetailed;

        internal void ClearScanner() { ScannerReadout = ScannerIndex = null; ScannerTargetId = null; }
        internal void ClearDetails() { OutcomeDetailed = HoverDetailed = PreviewDetailed = false; }
    }
}
