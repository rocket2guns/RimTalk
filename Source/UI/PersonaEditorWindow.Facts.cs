using System.Collections.Generic;
using RimTalk.Data;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimTalk.UI;

public partial class PersonaEditorWindow
{
    private const float FactRowHeight = 28f;

    private readonly List<PawnFact> _editingFacts = new();
    private Vector2 _factsScrollPos = Vector2.zero;

    private string _factsLabelName;
    private string _factsHeaderLabel;
    private string _factsKnownLabel;
    private string _factsKnownTooltip;
    private string _factsEmptyLabel;
    private string _factsAddLabel;
    private string _factsSaveLabel;
    private string _factsCountLabel;
    private int _factsCountShown = -1;
    private float _factsKnownWidth;

    private void LoadFacts()
    {
        _editingFacts.Clear();
        _factsScrollPos = Vector2.zero;

        var facts = Hediff_Persona.GetOrAddNew(_pawn)?.Facts;
        if (facts == null) return;

        for (var i = 0; i < facts.Count; i++)
        {
            var fact = facts[i];
            if (fact != null) _editingFacts.Add(new PawnFact(fact.Text ?? string.Empty, fact.Known));
        }
    }

    private void DrawFactsTab(Rect inRect)
    {
        Text.Font = GameFont.Small;
        RefreshFactLabels();

        const float contentTopPadding = 8f;
        const float spacing = 6f;
        const float buttonHeight = 28f;

        Rect headerRect = new Rect(inRect.x, inRect.y + contentTopPadding, inRect.width, 24f);
        DrawFactsHeader(headerRect);

        Rect saveButton = new Rect(inRect.xMax - 90f, inRect.yMax - buttonHeight, 90f, buttonHeight);
        float listTop = headerRect.yMax + spacing;
        float maxListHeight = saveButton.y - spacing - buttonHeight - spacing - listTop;
        float listHeight = _editingFacts.Count == 0 ? 44f : Mathf.Min(_editingFacts.Count * FactRowHeight, maxListHeight);
        Rect listRect = new Rect(inRect.x, listTop, inRect.width, listHeight);

        if (_editingFacts.Count == 0)
        {
            GUI.color = MutedGray;
            Widgets.Label(listRect, _factsEmptyLabel);
            GUI.color = Color.white;
        }
        else
        {
            DrawFactRows(listRect);
        }

        DrawAddFactButton(new Rect(inRect.x, listRect.yMax + spacing, 120f, buttonHeight));
        DrawSaveFactsButton(saveButton);
    }

    /// <summary>The tab is drawn every frame, so strings are only rebuilt when the pawn or row count changes.</summary>
    private void RefreshFactLabels()
    {
        string name = _pawn.LabelShort;
        if (_factsLabelName != name)
        {
            _factsLabelName = name;
            _factsHeaderLabel = "RimTalk.Facts.Header".Translate(name);
            _factsKnownLabel = "RimTalk.Facts.Known".Translate();
            _factsKnownTooltip = "RimTalk.Facts.KnownTooltip".Translate(name);
            _factsEmptyLabel = "RimTalk.Facts.Empty".Translate(name);
            _factsAddLabel = "+ " + "RimTalk.Facts.Add".Translate();
            _factsSaveLabel = "RimTalk.PersonaEditor.Save".Translate();
            // Box and gap as CheckboxLabeledLeft lays them out, plus slack so the label never wraps.
            _factsKnownWidth = 24f + 6f + Text.CalcSize(_factsKnownLabel).x + 4f;
        }

        if (_factsCountShown != _editingFacts.Count)
        {
            _factsCountShown = _editingFacts.Count;
            _factsCountLabel = "RimTalk.Facts.Count".Translate(_factsCountShown, PawnFactFormatter.MaxFacts);
        }
    }

    private void DrawFactsHeader(Rect rect)
    {
        Widgets.Label(rect, _factsHeaderLabel);
        Text.Anchor = TextAnchor.UpperRight;
        Widgets.Label(rect, _factsCountLabel);
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawFactRows(Rect outRect)
    {
        float contentHeight = _editingFacts.Count * FactRowHeight;
        float contentWidth = contentHeight > outRect.height ? outRect.width - 16f : outRect.width;
        int deleteIndex = -1;

        Widgets.BeginScrollView(outRect, ref _factsScrollPos, new Rect(0f, 0f, contentWidth, contentHeight));
        for (int i = 0; i < _editingFacts.Count; i++)
        {
            Rect row = new Rect(0f, i * FactRowHeight, contentWidth, FactRowHeight);
            if (DrawFactRow(row, _editingFacts[i])) deleteIndex = i;
        }
        Widgets.EndScrollView();

        if (deleteIndex < 0) return;

        _editingFacts.RemoveAt(deleteIndex);
        // Otherwise keyboard focus stays on the slot and typing lands in the row that moved up into it.
        GUI.FocusControl(null);
    }

    /// <summary>Returns true when the row's delete button was clicked.</summary>
    private bool DrawFactRow(Rect row, PawnFact fact)
    {
        const float gap = 6f;
        Rect knownRect = new Rect(row.x, row.y + 2f, _factsKnownWidth, 24f);
        Rect deleteRect = new Rect(row.xMax - 20f, row.y + 5f, 18f, 18f);
        Rect textRect = new Rect(knownRect.xMax + gap, row.y + 2f, deleteRect.x - knownRect.xMax - gap * 2f, 24f);

        UIUtil.CheckboxLabeledLeft(knownRect, _factsKnownLabel, ref fact.Known, _factsKnownTooltip);
        fact.Text = PawnFactFormatter.Truncate(Widgets.TextField(textRect, fact.Text));
        return DrawFlatDeleteButton(deleteRect);
    }

    private void DrawAddFactButton(Rect rect)
    {
        bool canAdd = _editingFacts.Count < PawnFactFormatter.MaxFacts;
        bool prevEnabled = GUI.enabled;
        GUI.enabled = prevEnabled && canAdd;

        if (UIUtil.ButtonText(rect, _factsAddLabel, active: canAdd) && canAdd)
        {
            _editingFacts.Add(new PawnFact(string.Empty, false));
            // The scroll view clamps this, which brings the new row into view.
            _factsScrollPos.y = _editingFacts.Count * FactRowHeight;
        }

        GUI.enabled = prevEnabled;
    }

    private void DrawSaveFactsButton(Rect rect)
    {
        var hediff = Hediff_Persona.GetOrAddNew(_pawn);
        bool prevEnabled = GUI.enabled;
        GUI.enabled = prevEnabled && hediff != null;

        if (UIUtil.ButtonText(rect, _factsSaveLabel, active: hediff != null) && hediff != null)
        {
            CommitEdits();
            Messages.Message("RimTalk.PersonaEditor.Updated".Translate(_pawn.LabelShort), MessageTypeDefOf.TaskCompletion, false);
            Close();
        }

        GUI.enabled = prevEnabled;
    }

    /// <summary>Stores the edits of every tab, so saving from one tab does not discard another's.</summary>
    private void CommitEdits()
    {
        PersonaService.SetPersonality(_pawn, _editingPersonality.Trim());
        PersonaService.SetTalkInitiationWeight(_pawn, _talkInitiationWeight);
        Hediff_Persona.GetOrAddNew(_pawn)?.SetFacts(_editingFacts);
    }
}
