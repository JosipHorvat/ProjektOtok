using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public sealed class SaveSlotMenu : MonoBehaviour
{
    private enum Prompt { None, Save, Replace, Delete, Load, Start, Saved, Deleted, Error }
    private static SaveSlotMenu current;
    private static int closedFrame = -1;
    public static bool BlocksInput => current || closedFrame == Time.frameCount;

    private const int PageSize = 6;
    private static readonly Color Ink = new(.035f,.09f,.105f,.98f);
    private static readonly Color Paper = new(1f,.91f,.74f);
    private static readonly Color Gold = new(.98f,.73f,.34f);
    private static readonly Color Muted = new(.61f,.72f,.71f);
    private static readonly Color Red = new(1f,.52f,.42f);
    private InventoryTheme theme;
    private SaveManager manager;
    private CheckpointSavePoint checkpoint;
    private Player player;
    private bool newGame, saving, accept, pad, stickHeld, paused, navigation;
    private int selected, openedFrame;
    private float oldScale;
    private bool oldCursor;
    private CursorLockMode oldLock;
    private Prompt prompt;
    private GameObject content, previousSelection;
    private EventSystem events;
    private SaveSlotInfo[] info;
    private bool[] exists;
    private string message;
    private bool ShowingResult => prompt is Prompt.Saved or Prompt.Deleted or Prompt.Error;

    public static void Open(CheckpointSavePoint point, Player target, bool startNewGame = false)
    {
        if (BlocksInput || !SaveManager.Instance || (SceneManagement.Instance && SceneManagement.Instance.IsLoading)) return;
        if (point && (!target || Time.timeScale <= 0 ||
            (GameManager.Instance && GameManager.Instance.IsGameplayInputLocked))) return;
        var go = new GameObject("Save slots", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        current = go.AddComponent<SaveSlotMenu>();
        current.newGame = startNewGame && !point;
        current.Begin(point, target);
    }

    private void Begin(CheckpointSavePoint point, Player target)
    {
        checkpoint = point;
        player = target;
        saving = point;
        openedFrame = Time.frameCount;
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280,720);
        scaler.matchWidthOrHeight = Screen.width * 9 >= Screen.height * 16 ? 1 : 0;
        oldCursor = Cursor.visible;
        oldLock = Cursor.lockState;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        events = EventSystem.current;
        if (events)
        {
            previousSelection = events.currentSelectedGameObject;
            navigation = events.sendNavigationEvents;
            events.sendNavigationEvents = false;
            events.SetSelectedGameObject(null);
        }
        if (saving)
        {
            oldScale = Time.timeScale;
            paused = true;
            if (GameManager.Instance) GameManager.Instance.PauseGame();
            else { target.InputReader?.SetTemporaryGameplayInputLocked(true); Time.timeScale = 0; }
        }
        ShowSlots(SaveManager.Instance);
    }

    private void ShowSlots(SaveManager service)
    {
        manager = service;
        theme = Resources.Load<InventoryTheme>("InventoryTheme");
        Refresh();
        selected = newGame ? Mathf.Max(0, Array.IndexOf(exists, false)) :
            saving ? manager.ActiveSlot : Mathf.Max(0, Array.FindIndex(info, x => x.IsOccupied));
        Draw();
    }

    private void Refresh()
    {
        info = new SaveSlotInfo[manager.ConfiguredSlotCount];
        exists = new bool[info.Length];
        for (int i = 0; i < info.Length; i++)
        {
            info[i] = manager.GetSlotInfo(i);
            exists[i] = manager.SlotExists(i);
        }
    }

    private void Update()
    {
        if (Time.frameCount == openedFrame) return;
        if (!manager || (saving && (!checkpoint || !player))) { Close(); return; }
        var k = Keyboard.current;
        var g = Gamepad.current;
        var stick = g != null ? g.leftStick.ReadValue() : Vector2.zero;
        bool flick = !stickHeld && stick.magnitude > .6f;
        if (flick) stickHeld = true;
        if (stick.magnitude < .3f) stickHeld = false;
        bool gamepad = g != null && (g.wasUpdatedThisFrame &&
            (flick || g.dpad.IsPressed() || g.buttonSouth.isPressed || g.buttonEast.isPressed || g.buttonWest.isPressed));
        if (gamepad && !pad) { pad = true; Draw(); }
        if (pad && (k?.anyKey.wasPressedThisFrame == true || Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 1))
        { pad = false; Draw(); }

        if (k?.escapeKey.wasPressedThisFrame == true || g?.buttonEast.wasPressedThisFrame == true ||
            Mouse.current?.rightButton.wasPressedThisFrame == true) { Back(); return; }
        if (k?.deleteKey.wasPressedThisFrame == true || g?.buttonWest.wasPressedThisFrame == true)
        { if (prompt == Prompt.None) AskDelete(selected); return; }

        int delta = 0;
        if (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) delta = -1;
        if (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) delta = 1;
        if (g != null && (g.dpad.up.wasPressedThisFrame || g.dpad.left.wasPressedThisFrame)) delta = -1;
        if (g != null && (g.dpad.down.wasPressedThisFrame || g.dpad.right.wasPressedThisFrame)) delta = 1;
        if (flick) delta = (Mathf.Abs(stick.x)>Mathf.Abs(stick.y) ? stick.x : -stick.y) > 0 ? 1 : -1;
        if (delta != 0)
        {
            if (ShowingResult) return;
            if (prompt != Prompt.None) accept = delta > 0;
            else selected = (selected + delta + info.Length) % info.Length;
            message = null;
            Draw();
            return;
        }
        if (k?.spaceKey.wasPressedThisFrame == true || k?.enterKey.wasPressedThisFrame == true ||
            g?.buttonSouth.wasPressedThisFrame == true)
        {
            if (prompt == Prompt.None) Choose(selected);
            else if (!ShowingResult && accept) Commit();
            else Back();
        }
    }

    private void Choose(int i)
    {
        selected = i;
        message = null;
        if (saving) Ask(exists[i] ? Prompt.Replace : Prompt.Save);
        else if (newGame) Ask(Prompt.Start);
        else if (info[i].IsOccupied) Ask(Prompt.Load);
        else
        {
            message = exists[i] ? "This save is unreadable." : "This slot is empty.";
            Draw();
        }
    }

    private void AskDelete(int i)
    {
        if (saving || newGame || !exists[i] || !manager.Settings.showDeleteButton) return;
        selected = i;
        Ask(Prompt.Delete);
    }

    private void Ask(Prompt action)
    {
        message = null;
        prompt = action;
        accept = action is Prompt.Save or Prompt.Load || (action == Prompt.Start && !exists[selected]);
        Draw();
    }

    private void Commit()
    {
        switch (prompt)
        {
            case Prompt.Delete:
                prompt = manager.DeleteSlot(selected) ? Prompt.Deleted : Prompt.Error;
                message = "Could not delete the save. Check file permissions.";
                break;
            case Prompt.Start:
                if (SceneManagement.Instance && !SceneManagement.Instance.IsLoading)
                {
                    SceneManagement.Instance.StartNewGame(selected);
                    Close();
                    return;
                }
                prompt = Prompt.Error;
                message = "Could not start a new game.";
                break;
            case Prompt.Load:
                if (SceneManagement.Instance && !SceneManagement.Instance.IsLoading &&
                    SceneManagement.Instance.LoadSavedGame(selected))
                {
                    Close();
                    return;
                }
                prompt = Prompt.Error;
                message = "Could not load this save. Try another slot.";
                break;
            case Prompt.Save:
            case Prompt.Replace:
                bool saved = checkpoint && player && manager.SaveCheckpoint(selected,
                    checkpoint.CheckpointId, player.transform.position, prompt == Prompt.Replace);
                prompt = saved ? Prompt.Saved : Prompt.Error;
                message = "Could not save. Check available storage or try another slot.";
                break;
            default: return;
        }
        if (prompt != Prompt.Error) message = null;
        Refresh();
        Draw();
    }

    private void Back()
    {
        if (prompt is Prompt.None or Prompt.Saved) { Close(); return; }
        prompt = Prompt.None;
        message = null;
        Draw();
    }

    private void Close()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (current != this) return;
        current = null;
        closedFrame = Time.frameCount;
        if (events)
        {
            events.sendNavigationEvents = navigation;
            events.SetSelectedGameObject(previousSelection ? previousSelection : null);
        }
        Cursor.lockState = oldLock;
        Cursor.visible = oldCursor;
        if (!paused) return;
        if (GameManager.Instance) GameManager.Instance.ResumeGame();
        else if (player) player.InputReader?.SetTemporaryGameplayInputLocked(false);
        Time.timeScale = oldScale;
    }

    private RectTransform Rect(string label, float x, float y, float w, float h)
    {
        var t = (RectTransform)new GameObject(label, typeof(RectTransform)).transform;
        t.SetParent(content.transform, false);
        t.anchoredPosition = new Vector2(x+w/2-640,360-y-h/2);
        t.sizeDelta = new Vector2(w,h);
        return t;
    }

    private Image Panel(float x,float y,float w,float h,Color color,Action click = null)
    {
        var image = Rect("Panel",x,y,w,h).gameObject.AddComponent<Image>();
        image.color = color;
        if (click != null)
        {
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation {mode=Navigation.Mode.None};
            button.onClick.AddListener(() => { if (Time.frameCount != openedFrame) click(); });
        }
        return image;
    }

    private void Text(string value,float x,float y,float w,float h,float size,Color color,bool title=false,bool centered=false)
    {
        var text = Rect(value,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        var font = theme ? (title ? theme.bold : theme.regular) : null;
        if (font) text.font = font;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
    }

    private void Draw()
    {
        if (content)
        {
            content.SetActive(false);
            if (Application.isPlaying) Destroy(content);
            else DestroyImmediate(content);
        }
        content = new GameObject("Case records", typeof(RectTransform));
        content.transform.SetParent(transform,false);
        var bg = Panel(-800,-800,2880,2320,Color.white);
        if (theme) bg.sprite = theme.backgroundDesk;
        Panel(-800,-800,2880,2320,new Color(.026f,.018f,.02f,.76f));
        Panel(82,40,1116,640,Gold);
        Panel(84,42,1112,636,Ink);
        int start = selected / PageSize * PageSize;
        int pages = (info.Length + PageSize - 1) / PageSize;
        string heading = newGame ? "CHOOSE A SLOT" : "CASE RECORDS";
        if (pages > 1) heading += $"    {start / PageSize + 1} / {pages}";
        Text(newGame ? "NEW GAME" : saving ? "SAVE GAME" : "LOAD GAME",130,58,650,56,39,Paper,true);
        Text(heading,848,66,312,44,20,Gold,true,true);
        Panel(110,120,1060,1,Gold);
        Text("SLOT",124,129,94,32,17,Muted,true,true);
        Text("AREA",250,129,300,32,17,Muted,true);
        Text("PLAY TIME",644,129,170,32,17,Muted,true,true);
        Text("LAST SAVED",855,129,295,32,17,Muted,true,true);
        for (int i=start; i<Mathf.Min(info.Length,start+PageSize); i++)
        {
            int index=i;
            var slot=info[i];
            float y=170+(i-start)*69;
            bool focus=i==selected;
            Color fg = focus ? Paper : Muted;
            Panel(110,y,1060,63,focus ? new Color(.115f,.26f,.27f) :
                new Color(.025f,.066f,.078f),()=>Choose(index));
            if (focus)
            {
                Panel(110,y,5,63,Gold).raycastTarget=false;
                Panel(1165,y,5,63,Gold).raycastTarget=false;
            }
            Panel(228,y+13,1,37,focus ? Gold : new Color(.16f,.25f,.26f)).raycastTarget=false;
            Text((i+1).ToString("00"),124,y,94,63,25,focus?Gold:Muted,true,true);
            Text(slot.IsOccupied ? slot.SceneName : exists[i] ? "Unreadable save" : "Empty slot",
                250,y,380,63,slot.IsOccupied ? 23 : 20,exists[i] && !slot.IsOccupied ? Red : fg,slot.IsOccupied);
            if (slot.IsOccupied)
            {
                var t=TimeSpan.FromSeconds(Mathf.Clamp(slot.PlaytimeSeconds,0,315360000));
                Text($"{(int)t.TotalHours:00}h {t.Minutes:00}m",644,y,170,63,21,fg,false,true);
                if (DateTimeOffset.TryParse(slot.LastSavedAtUtc,out var date))
                    Text(date.LocalDateTime.ToString("dd MMM yyyy   HH:mm",System.Globalization.CultureInfo.InvariantCulture),
                        855,y,295,63,20,fg,false,true);
            }
        }
        Panel(110,602,1060,1,Gold);
        if (prompt == Prompt.None && message != null)
            Text(message,110,579,1060,23,17,Gold,false,true);
        bool showDelete = !saving && !newGame && manager.Settings.showDeleteButton;
        float x = showDelete ? 310 : 420;
        Hint(x, "W / S", "D-pad", "Move", Paper);
        Hint(x+220, "Space", "A", "Select", Paper);
        if (showDelete) Hint(x+440, "Del", "X", "Delete", exists[selected] ? Red : Muted);
        Hint(x+(showDelete ? 660 : 440), "Esc", "B", "Back", Paper);
        if (prompt != Prompt.None) DrawDialog();
    }

    private void Hint(float center, string keyboard, string controller, string action, Color color)
    {
        bool dpad = pad && controller == "D-pad";
        float width = pad ? 34 : 80;
        var cap = Panel(center-width-5,623,width,34,theme ? Color.white : Gold);
        cap.raycastTarget = false;
        if (theme)
        {
            cap.sprite = dpad ? theme.inputDpad : pad ? theme.inputPad : theme.inputKey;
            cap.preserveAspect = pad;
        }
        if (!dpad || !theme)
            Text(pad ? controller : keyboard,center-width-5,623,width,34,16,pad && theme ? Paper : Ink,true,true);
        Text(action,center+5,620,100,40,19,color,true);
    }

    private void DrawDialog()
    {
        var slot = info[selected];
        string number = (selected + 1).ToString("00");
        string record = slot.IsOccupied ? slot.SceneName : exists[selected] ? "Unreadable save" : "Empty slot";
        if (slot.IsOccupied && DateTimeOffset.TryParse(slot.LastSavedAtUtc, out var date))
            record += "   /   " + date.LocalDateTime.ToString("dd MMM yyyy   HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        var (title, detail, action) = prompt switch
        {
            Prompt.Save => ("Save your progress?", "Your current progress will be saved here.", "Save"),
            Prompt.Replace => ("Overwrite this save?", "The previous save will be permanently replaced.", "Overwrite"),
            Prompt.Delete => ("Delete this save?", "This permanently deletes the selected save.", "Delete"),
            Prompt.Load => ("Load this save?", "Resume from the saved checkpoint.", "Load"),
            Prompt.Start => ("Start a new game?", exists[selected]
                ? "Your old save stays until you overwrite it at a save point."
                : "Save at a save point to keep your progress.", "Start"),
            Prompt.Saved => ("Game saved", "Your progress has been saved successfully.", "Resume"),
            Prompt.Deleted => ("Save deleted", "This slot is now available.", "OK"),
            _ => ("Action failed", message, "Back")
        };

        bool warning = prompt is Prompt.Replace or Prompt.Delete or Prompt.Error;
        Color accent = warning ? Red : ShowingResult ? new Color(.42f,.93f,.73f) : Gold;
        Panel(-800,-800,2880,2320,new Color(0,0,0,.78f));
        Panel(280,207,720,306,accent);
        Panel(282,209,716,302,Ink);
        Text($"SLOT {number}    /    {record}",310,226,660,32,18,accent,true,true);
        Panel(322,268,636,1,accent).raycastTarget = false;
        Text(title,305,277,670,55,33,Paper,true,true);
        Text(detail,298,334,684,40,20,Muted,false,true);
        if (ShowingResult)
        {
            Panel(510,406,260,58,accent,Back);
            Text(action,510,406,260,58,22,Ink,true,true);
            return;
        }
        Panel(354,390,270,56,accept ? Ink : Gold,Back);
        Text("Cancel",354,390,270,56,22,accept ? Paper : Ink,true,true);
        Panel(656,390,270,56,accept ? accent : Ink,Commit);
        Text(action,656,390,270,56,22,accept ? Ink : accent,true,true);
        Text(pad ? "D-pad   Choose      A   Confirm      B   Cancel" :
            "A / D   Choose      Space   Confirm      Esc   Cancel",310,457,660,34,17,Muted,false,true);
    }
}
