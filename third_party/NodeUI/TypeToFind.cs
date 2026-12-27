#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NodeUI.Widgets;

namespace NodeUI
{
    /// <summary>Civ's persistent typeahead session, with fixed manual clearing/result navigation.</summary>
    internal sealed class TypeToFind
    {
        private readonly UIManager _manager;
        private Container? _scope;
        private Widget? _owner;
        private string? _anchorKey;
        private string _query = "";
        private string _composition = "";
        // The search underneath help, restored on return. Help can have its own search meanwhile.
        private (Container Scope, Widget Owner, string? Anchor, string Query)? _suspended;
        internal TypeToFind(UIManager manager) { _manager = manager; }
        internal string Query => _query;
        internal bool HasQuery => _scope != null && Active(_scope);
        internal bool ClearActive() => _scope != null && Clear(_scope);
        internal bool BackspaceActive() => _scope != null && Backspace(_scope);

        internal bool Active(Container scope)
        {
            if (_scope?.Manager != _manager || _owner?.Manager != _manager || _manager.ActiveRoot != _owner) Reset();
            return _query.Length > 0 && _scope == scope;
        }

        private void Reset() { CancelSearchLoad(); _scope = null; _owner = null; _anchorKey = null; _query = ""; }
        internal void ClearForAction() => Reset();

        internal bool CanSearch(Container scope) => scope.TypeToFindEnabled
            && !_manager.CurrentPath.Any(w => w is GameView || w is ITextInputBlocker);

        internal bool UpdateComposition(Container scope, string text)
        {
            bool accepts = CanSearch(scope) && _manager.CurrentPath.Contains(scope);
            if (!accepts) text = "";
            if (_composition == text) return accepts;
            _composition = text;
            if (text.Length > 0) _manager.Announce(text);
            return accepts;
        }

        internal bool Append(Container scope, string text)
        {
            if (string.IsNullOrEmpty(text) || !CanSearch(scope)) return false;
            bool active = Active(scope);
            if (!active && !TypeaheadSearch.IsValidSearchStartCharacter(text)) return false;
            if (!scope.Route("Search", true, text, ActionOrigin.Search)) return true;
            if (!active)
            {
                Reset(); _scope = scope; _owner = scope.Root;
                _anchorKey = _manager.FocusedWidget?.EffectiveFocusKey;
            }
            ClearTreeDescent(scope);
            string folded = TypeaheadSearch.FoldText(text);
            bool repeat = _query.Length == 1 && _query[0] < 128 && text.Length == 1 && text[0] < 128 && _query == folded;
            if (!repeat) _query += folded;
            scope.Route("Search", false, _query, ActionOrigin.Search);
            CancelSearchLoad();
            var matches = Results(scope);
            if (matches.Count == 0) { NoMatch(); return false; }
            int index = repeat ? matches.FindIndex(r => r.Matches(_manager.FocusedWidget)) : -1;
            return Choose(matches[(index + 1) % matches.Count]);
        }

        internal bool Backspace(Container scope)
        {
            if (!Active(scope)) return false;
            ClearTreeDescent(scope);
            // One Unicode scalar, as in Civ's full UTF-8-character deletion (never half a surrogate).
            int length = _query.Length;
            int remove = length >= 2 && char.IsLowSurrogate(_query[length - 1]) && char.IsHighSurrogate(_query[length - 2]) ? 2 : 1;
            var proposed = _query.Substring(0, length - remove);
            if (!scope.Route("Search", true, proposed, ActionOrigin.Search)) return true;
            _query = proposed;
            scope.Route("Search", false, _query, ActionOrigin.Search);
            if (_query.Length == 0) { Reset(); _manager.Announce(_manager.Services.T("search.cleared")); return true; }
            CancelSearchLoad();
            var matches = Results(scope);
            if (matches.Count == 0) { NoMatch(); return false; }
            return Choose(matches[0]);
        }

        internal bool Navigate(Container scope, int direction)
        {
            if (!Active(scope)) return false;
            var matches = Results(scope);
            if (matches.Count == 0) { NoMatch(); return true; }
            int index = -1;
            for (var node = _manager.FocusedWidget; node != null && node != scope; node = node.Parent)
            {
                index = matches.FindIndex(result => result.Matches(node));
                if (index >= 0) break;
            }
            int next = index < 0 ? (direction > 0 ? 0 : matches.Count - 1) : index + direction;
            bool wrapped = next < 0 || next >= matches.Count;
            next = (next + matches.Count) % matches.Count;
            if (Choose(matches[next]) && wrapped) scope.NotifySearchWrap(direction);
            return true;
        }

        internal bool Clear(Container scope)
        {
            if (!Active(scope)) return false;
            if (!scope.Route("Search", true, "", ActionOrigin.Search)) return true;
            Reset();
            scope.Route("Search", false, "", ActionOrigin.Search);
            _manager.Announce(_manager.Services.T("search.cleared"));
            return true;
        }

        internal void FocusChanged(IReadOnlyList<Widget> path)
        {
            var root = path.FirstOrDefault();
            if (_scope != null && root?.PreservesPreviousFocus == true && _owner != null && !_owner.PreservesPreviousFocus)
            {
                _suspended = (_scope, _owner, _anchorKey, _query);
                Reset();
            }
            if (_scope != null && !path.Contains(_scope)) Reset();
            if (_suspended == null || _suspended.Value.Owner != root) return;
            var search = _suspended.Value;
            _suspended = null;
            if (path.Contains(search.Scope)) (_scope, _owner, _anchorKey, _query) = search;
        }

        internal void Detached(Widget widget)
        {
            if (widget == _scope || widget == _owner) Reset();
            if (widget == _suspended?.Scope || widget == _suspended?.Owner) _suspended = null;
        }

        private void CancelSearchLoad()
        {
            if (_scope is RowCollection rows) rows.CancelPendingSearch();
        }

        private readonly struct Match(Widget? widget, RowCollection? source, int index)
        {
            internal bool Matches(Widget? target) => source == null ? widget == target : source.RowOf(target) == index;
            internal bool Choose(TypeToFind session) => source == null ? widget != null && session.ChooseWidget(widget) : source.FocusSearchIndex(index);
        }

        private bool Choose(Match match) => match.Choose(this);

        private List<Match> Results(Container scope)
        {
            if (scope is RowCollection rows && rows.HasPageSource && rows.SearchIndices != null)
                return rows.SearchIndices(_query).Where(i => i >= 0 && i < rows.TotalItems).Distinct()
                    .Select(i => new Match(null, rows, i)).ToList();
            var anchor = _manager.FindByFocusKey(scope, _anchorKey) ?? _manager.FocusedWidget;
            return (scope.SearchProvider?.Invoke(scope, _query, anchor) ?? TypeaheadSearch.FindResults(scope, _query, anchor, scope.SearchDescriptions))
                .Select(result => new Match(result.Candidate.Widget, null, -1)).ToList();
        }

        internal (int Index, int Total)? Position(Widget target)
        {
            if (!HasQuery || target != _manager.FocusedWidget) return null;
            var results = Results(_scope!);
            int index = results.FindIndex(r => r.Matches(target));
            return index < 0 ? null : (index + 1, results.Count);
        }

        private bool ChooseWidget(Widget target)
        {
            if (target.Manager != _manager || target.Root != _owner || target.IsLocallyHidden()) return false;
            if (target.Expanded) target.ClearDescent();
            return _manager.Focus(target, FocusOptions.Search);
        }

        private static void ClearTreeDescent(Container scope)
        {
            if (scope is Tree) foreach (var node in scope.Walk().Where(w => w.Expanded)) node.ClearDescent();
        }

        private void NoMatch() => _manager.Announce(_manager.Services.T("search.no_match"));
    }
}
