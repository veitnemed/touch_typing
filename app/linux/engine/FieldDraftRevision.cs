namespace TouchTypingStudio;

// A URL occupies one line of a saved note. Its caret survives every focus
// change. Verification deliberately requires another copy from the note, so
// pressing Ctrl+V again with the original address cannot validate the edit.
internal sealed partial class FieldBoard
{
    private const int UrlLine = 1;
    private AssemblyDocument mailUrl;
    private bool EditingDraft => mailUrl != null && At(Desk) &&
        Goal?.Action is FieldOp.ReviseLink or FieldOp.VerifyLink;
    private bool UrlSelected => mailUrl != null && mailUrl.Selected == mailUrl.Text;
    private string SelectUrlHint => mailUrl.Caret == mailUrl.Text.Length ?
        "Shift+Home — выделить адрес до начала строки" :
        mailUrl.Caret == 0 ? "Shift+End — выделить адрес до конца строки" : "Home — к началу ссылки";
    private bool CopiedFromDraft => Goal?.Action == FieldOp.VerifyLink && clip != null && clip.Page == Desk &&
        clip.Link && clip.Revision == revision && clip.Text == mailUrl.Text;

    private void PrepareDraft()
    {
        if (plan.StaleUrl.Length == 0) return;
        var (label, note) = material switch
        {
            0 => ("Копирование перед закрытием смены", "После сверки оставьте обе описи дежурному."),
            1 => ("Приём документов", "Первый лист остаётся у вас. На втором нужна подпись получателя."),
            _ => ("Распределение работы", "На первом листе указан срок, на втором — ответственный.")
        };
        messageLines.Add(label);
        messageLines.Add(plan.StaleUrl);
        messageLines.Add(note);
        mailUrl = new("Ссылка", plan.StaleUrl);
    }

    private bool DraftKey(EditorKey key)
    {
        if (!EditingDraft) return false;
        if (key.Motion && !key.Alt)
        {
            mailUrl.Move(key.Key, key.Ctrl, key.Shift);
            Notice("");
            return true;
        }
        if (!key.Control) return false;
        if (key.Key == "V" && Goal.Action == FieldOp.ReviseLink)
        {
            if (clip == null) Notice("Сначала скопируйте адрес нужного раздела");
            else if (!Correct(clip)) Reject(Explain(clip));
            else if (!UrlSelected) Reject("Сначала выделите только прежний адрес");
            else
            {
                messageLines[UrlLine] = clip.Text;
                mailUrl = new("Ссылка", clip.Text);
                mailUrl.Place(clip.Text.Length);
                revision++;
                Accept();
            }
            return true;
        }
        if (key.Key == "C" && Goal.Action == FieldOp.VerifyLink)
        {
            if (!UrlSelected) { Notice("Выделите ссылку в исправленном письме"); return true; }
            clip = new(Desk, [], false, true, mailUrl.Text, revision);
            Notice("Адрес из письма скопирован");
            return true;
        }
        if (key.Key == "Z" && Goal.Action == FieldOp.VerifyLink)
        {
            messageLines[UrlLine] = plan.StaleUrl;
            mailUrl = new("Ссылка", plan.StaleUrl);
            completed--;
            log.RemoveAt(completed);
            clip = null;
            revision++;
            manualHint = false;
            mistakes = 0;
            Notice("Возвращён прежний адрес");
            return true;
        }
        return false;
    }

    private string VerifyAddressHint()
    {
        if (!CopiedFromDraft || !NewBrowserTab)
            return "Esc — вернитесь к письму";
        return VerifiedAddressPaste ? "Enter — проверить ссылку" :
            input.Text.Length == 0 ? "Ctrl+V — вставить адрес из письма" : "Ctrl+A — выделить адрес";
    }

    private void VerifyDraftAddress(string value)
    {
        if (!NewBrowserTab)
        {
            Notice("Откройте новую вкладку. Эта страница останется на месте.");
            return;
        }
        var g = Goal;
        if (value != messageLines[UrlLine] || value != g.Page.RowAddress(g.Row))
        {
            Reject("Адрес должен совпадать с исправленной ссылкой из письма");
            return;
        }
        if (FollowAddress(value) && At(g.Page) && Page.Detail && Page.Current == g.Row)
        {
            EndInput();
            Accept();
        }
        else Notice("Не удалось открыть выбранный раздел");
    }
}
