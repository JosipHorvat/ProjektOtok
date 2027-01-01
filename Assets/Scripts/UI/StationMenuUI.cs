using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public abstract class StationMenuUI : MonoBehaviour
{
    protected enum Page { Upgrades, Attachments, Recipes, Buy, Sell }
    protected abstract Page[] Pages { get; }
    protected abstract string Heading { get; }
    protected abstract void Populate();
    protected sealed class Job
    {
        public string subject, title, action, summary, preview, blocked, success;
        public Sprite icon;
        public long cost;
        public Func<(bool ok, string feedback)> trade;
        public Func<InventoryOperationResult> apply;
    }

    private static readonly Color Ink = new Color32(11,31,35,255);
    private static readonly Color Paper = new Color32(255,235,194,255);
    private static readonly Color Gold = new Color32(248,188,94,255);
    private static readonly Color Mint = new Color32(100,233,193,255);
    private static readonly Color Red = new Color32(255,150,119,255);
    private const int PageSize = 5;
    protected readonly List<Job> jobs = new();
    protected MonoBehaviour station;
    protected PlayerItemInventory inventory;
    private InventoryTheme theme;
    private RectTransform root, sheet;
    private CanvasGroup fade;
    protected Page page;
    private int selected, openedFrame;
    private bool confirming, accept, pad, stickHeld;
    private string status;
    private Color statusColor;
    private float openedAt;
    private int closedFrame = -1;
    public bool ClosedThisFrame => closedFrame == Time.frameCount;
    public bool CanSwitchToInventory => IsOpen && !confirming;
    public bool IsOpen => root && root.gameObject.activeSelf;

    protected bool Show(MonoBehaviour source, Player player)
    {
        if (!source || !player || !player.TryGetComponent(out inventory)) return false;
        station = source;
        if (!root)
        {
            theme = GetComponent<IngameUIManager>().Theme;
            if (!theme) return false;
            root = (RectTransform)new GameObject(Heading,typeof(RectTransform),typeof(Image),typeof(CanvasGroup)).transform;
            root.SetParent(transform,false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            var desk = root.GetComponent<Image>();
            desk.sprite = theme.backgroundDesk;
            desk.color = new Color(.56f,.55f,.57f);
            fade = root.GetComponent<CanvasGroup>();
        }
        root.gameObject.SetActive(true);
        root.SetAsLastSibling();
        openedAt = Time.unscaledTime;
        openedFrame = Time.frameCount;
        confirming = stickHeld = false;
        pad = Gamepad.current?.buttonNorth.isPressed == true;
        EventSystem.current?.SetSelectedGameObject(null);
        Switch(Pages[0]);
        Animate();
        return true;
    }

    public void CloseFromOwner()
    {
        if (IsOpen) closedFrame = Time.frameCount;
        if (root) root.gameObject.SetActive(false);
        inventory = null;
        station = null;
        jobs.Clear();
        confirming = false;
    }

    private void Switch(Page target)
    {
        page = target;
        selected = 0;
        status = null;
        Rebuild();
    }

    private void Rebuild()
    {
        jobs.Clear();
        Populate();
        selected = Mathf.Clamp(selected,0,Mathf.Max(0,jobs.Count-1));
        Draw();
    }

    private void Select(int index)
    {
        selected = (index+jobs.Count)%jobs.Count;
        status = null;
        Draw();
    }

    protected void Ask()
    {
        if (jobs.Count == 0 || jobs[selected].blocked != null) return;
        confirming = true;
        accept = false;
        Draw();
    }

    protected void Back()
    {
        if (!confirming) { IngameUIManager.Instance?.ResumeGame(); return; }
        confirming = false;
        Draw();
    }

    protected void Commit()
    {
        if (!confirming || !IsOpen || !station || !inventory) return;
        confirming = false;
        var job = jobs[selected];
        if (job.trade != null)
        {
            var trade = job.trade();
            status = trade.feedback;
            statusColor = trade.ok ? Mint : Red;
            Rebuild();
            return;
        }
        var result = job.apply();
        status = result.Succeeded ? job.success : result.Failure == InventoryOperationFailure.NoSpace
            ? "Make room in your case first." : "Action unavailable. Check your case and credits.";
        statusColor = result.Succeeded ? Mint : Red;
        Rebuild();
    }

    private void Animate()
    {
        float t = Mathf.Clamp01((Time.unscaledTime-openedAt)/.22f);
        fade.alpha = Mathf.SmoothStep(0,1,t);
        sheet.localScale = Vector3.one * Mathf.Min(root.rect.width/1280,root.rect.height/720);
        sheet.anchoredPosition = Vector2.down * (30*(1-t)*(1-t));
    }

    protected void Update()
    {
        if (!IsOpen) return;
        if (!station || !inventory) { IngameUIManager.Instance?.ResumeGame(); return; }
        Animate();
        if (Time.frameCount == openedFrame) return;
        var k = Keyboard.current;
        var g = Gamepad.current;
        var mouse = Mouse.current;
        var stick = g != null ? g.leftStick.ReadValue() : Vector2.zero;
        bool flick = !stickHeld && stick.magnitude > .6f;
        if (flick) stickHeld = true;
        if (stick.magnitude < .3f) stickHeld = false;
        bool horizontal = flick && Mathf.Abs(stick.x)>Mathf.Abs(stick.y);
        int x = horizontal ? Math.Sign(stick.x) : 0;
        int y = flick && !horizontal ? -Math.Sign(stick.y) : 0;
        if (g != null)
        {
            if (g.leftShoulder.wasPressedThisFrame || g.dpad.left.wasPressedThisFrame) x=-1;
            if (g.rightShoulder.wasPressedThisFrame || g.dpad.right.wasPressedThisFrame) x=1;
            if (g.dpad.up.wasPressedThisFrame) y=-1;
            if (g.dpad.down.wasPressedThisFrame) y=1;
        }
        bool previousPad = pad;
        if (x != 0 || y != 0 || g?.buttonSouth.wasPressedThisFrame == true || g?.buttonEast.wasPressedThisFrame == true) pad=true;
        if (k?.anyKey.wasPressedThisFrame == true || (mouse != null && mouse.delta.ReadValue().sqrMagnitude > 1)) pad=false;
        if (k != null)
        {
            if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) x=-1;
            if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) x=1;
            if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) y=-1;
            if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) y=1;
        }
        if (!confirming && mouse != null && mouse.scroll.ReadValue().y != 0) y=-Math.Sign(mouse.scroll.ReadValue().y);
        if (k?.escapeKey.wasPressedThisFrame == true || g?.buttonEast.wasPressedThisFrame == true ||
            g?.startButton.wasPressedThisFrame == true || mouse?.rightButton.wasPressedThisFrame == true)
        { Back(); return; }
        if (confirming && (x!=0 || y!=0)) { accept=(x!=0?x:y)>0; Draw(); return; }
        if (x!=0) { Switch(Pages[(Array.IndexOf(Pages,page)+x+Pages.Length)%Pages.Length]); return; }
        if (y!=0 && jobs.Count>0) { Select(selected+y); return; }
        if (k?.spaceKey.wasPressedThisFrame == true || k?.enterKey.wasPressedThisFrame == true || g?.buttonSouth.wasPressedThisFrame == true)
        {
            if (!confirming) Ask();
            else if (accept) Commit();
            else Back();
            return;
        }
        if (previousPad!=pad) Draw();
    }

    private Image Panel(float x,float y,float w,float h,Color color,Action click=null,Sprite sprite=null)
    {
        var image = Box("Panel",x,y,w,h).gameObject.AddComponent<Image>();
        image.color = color;
        image.sprite = sprite;
        if (click != null)
        {
            var trigger = image.gameObject.AddComponent<EventTrigger>();
            var entry = new EventTrigger.Entry { eventID=EventTriggerType.PointerClick };
            entry.callback.AddListener(data =>
            {
                if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left &&
                    Time.frameCount != openedFrame && image && image.gameObject.activeInHierarchy) click();
            });
            trigger.triggers.Add(entry);
        }
        return image;
    }

    private RectTransform Box(string label,float x,float y,float w,float h)
    {
        var t = (RectTransform)new GameObject(label,typeof(RectTransform)).transform;
        t.SetParent(sheet,false);
        t.anchoredPosition = new Vector2(x+w/2-640,360-y-h/2);
        t.sizeDelta = new Vector2(w,h);
        return t;
    }

    private void Label(string value,float x,float y,float w,float h,int size,Color color,bool center=false,bool bold=false)
    {
        var text = Box("Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = bold ? theme.bold : theme.regular;
        text.text = value;
        text.color = color;
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = Mathf.Min(14,size);
        text.enableAutoSizing = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.alignment = center ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
        text.raycastTarget = false;
    }

    private void Button(string caption,float x,float y,float width,Action click,bool focus=false)
    {
        Panel(x,y,width,51,Color.white,click,click==null ? theme.controlsDisabled :
            focus ? theme.controlsSelected : theme.controlsNormal);
        Label(caption,x+10,y,width-20,51,21,focus && click!=null ? Ink : Paper,true,true);
    }

    private void Draw()
    {
        if (sheet)
        {
            sheet.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(sheet.gameObject);
            else DestroyImmediate(sheet.gameObject);
        }
        sheet = (RectTransform)new GameObject(Heading + " layout",typeof(RectTransform)).transform;
        sheet.SetParent(root,false);
        sheet.sizeDelta = new Vector2(1280,720);
        Animate();
        Panel(44,30,1192,660,Gold);
        Panel(46,32,1188,656,Ink);
        Label(Heading,84,43,675,66,39,Paper,false,true);
        Label($"{inventory.Credits:N0}   CREDITS",895,49,302,52,24,Gold,true,true);
        Panel(79,110,1122,2,Gold);
        for (int i=0;i<Pages.Length;i++)
        {
            var target = Pages[i];
            float step = 633f/Pages.Length;
            Button(target.ToString(),80+step*i,132,step-6,()=>Switch(target),page==target);
        }

        int start = selected/PageSize*PageSize;
        for (int i=start;i<Math.Min(start+PageSize,jobs.Count);i++)
        {
            int index=i;
            var job = jobs[i];
            bool focus = i==selected;
            float y=204+(i-start)*75;
            Panel(81,y,626,69,focus ? new Color(.13f,.29f,.30f) : new Color(.025f,.061f,.073f),
                ()=> { if (selected==index) Ask(); else Select(index); });
            if (focus) Panel(81,y,5,69,Mint).raycastTarget=false;
            if (job.icon)
            {
                var icon=Panel(102,y+8,78,53,Color.white,null,job.icon);
                icon.preserveAspect=true;
                icon.raycastTarget=false;
            }
            Label(job.subject,200,y+5,335,25,16,focus?Mint:Gold);
            Label(job.title,200,y+27,330,37,22,Paper,false,true);
            string tag = page==Page.Sell && job.blocked!=null ? "-" : job.trade != null ? $"{job.cost} CR" : job.blocked=="MAX" ? "MAX" : page==Page.Upgrades ? job.summary : job.action;
            Label(tag,536,y+6,150,56,17,job.blocked!=null?Gold:Paper,true,true);
        }

        var paper = Panel(725,125,480,486,Color.white,null,theme.notebookJournal);
        paper.raycastTarget=false;
        Panel(1087,119,42,82,Color.white,null,theme.notebookClip).raycastTarget=false;
        var brown = new Color(.20f,.105f,.065f);
        if (jobs.Count==0)
        {
            string reason = page switch {
                Page.Sell => "Your case is empty.",
                Page.Buy => "No supplies available.",
                Page.Upgrades => "Carry a firearm to view upgrades.",
                Page.Attachments => "Bring a firearm and a compatible attachment.",
                _ => "No recipes at this workbench."
            };
            Label(reason,118,315,548,104,23,Paper,true);
            if (status != null) Label(status,83,577,624,46,18,statusColor,true,true);
            Label("FIELD NOTES",794,192,355,56,30,brown,true,true);
            Label(page==Page.Sell ? "Items in storage must be withdrawn before selling." : page==Page.Recipes ? "Available recipes depend on the station." :
                "Only equipment in your case is available here. Retrieve stored items from the stash first.",
                795,267,350,164,22,brown,true);
        }
        else
        {
            var job = jobs[selected];
            Label(job.subject,790,163,302,40,19,brown,false,true);
            Label(job.title,790,208,355,45,28,brown,false,true);
            Panel(790,260,350,2,brown);
            if (job.icon) Panel(813,273,300,108,Color.white,null,job.icon).preserveAspect=true;
            Label(job.summary,790,382,350,32,19,brown,true,true);
            Label(job.preview,791,418,349,94,19,brown,true);
            string action = job.action + (page==Page.Upgrades || job.trade != null ? $"   /   {job.cost} Credits" : "");
            Button(job.blocked ?? action,800,522,331,job.blocked==null ? Ask : null,true);
            if (jobs.Count>PageSize)
            {
                Button("<",92,577,66,()=>Select(Math.Max(0,start-PageSize)));
                Label($"{start/PageSize+1} / {(jobs.Count+PageSize-1)/PageSize}",160,579,100,45,18,Paper,true);
                Button(">",260,577,66,()=>Select(Math.Min(jobs.Count-1,start+PageSize)));
            }
            Label(status ?? (job.blocked=="Not enough credits" ? $"Cost   {job.cost} Credits" : ""),
                jobs.Count>PageSize ? 336 : 83,577,jobs.Count>PageSize ? 370 : 624,46,18,status==null?Gold:statusColor,true,true);
        }
        Panel(80,630,1120,1,Gold);
        Label(pad ? "LB / RB    Tabs          D-pad    Browse          A    Select          B    Back" :
            "A / D    Tabs          W / S    Browse          Space    Select          Esc    Back",95,636,886,43,18,Paper,true);
        Button("Close",1025,634,170,Back);
        if (confirming) DrawConfirmation(jobs[selected]);
    }

    private void DrawConfirmation(Job job)
    {
        Panel(-2000,-2000,5300,4800,new Color(0,0,0,.8f));
        Panel(290,172,700,376,Gold);
        Panel(292,174,696,372,Ink);
        Label(job.subject,322,195,636,37,20,Gold,true,true);
        Label($"{job.action} {job.title}?",325,238,630,54,30,Paper,true,true);
        Label(job.preview,336,295,608,96,20,Paper,true);
        string effect = page switch {
            Page.Sell => $"Receive   {job.cost} Credits       Balance   {inventory.Credits}  >  {inventory.Credits+job.cost}",
            Page.Buy or Page.Upgrades => $"Cost   {job.cost} Credits       Balance   {inventory.Credits}  >  {inventory.Credits-job.cost}",
            Page.Recipes => "Crafting consumes the listed materials.",
            _ => job.action=="Remove" ? "Return this part to your case." : "Fit this part to the selected weapon."
        };
        Label(effect,327,394,626,42,20,Mint,true,true);
        Button("Cancel",349,455,270,Back,!accept);
        Button(job.action,661,455,270,Commit,accept);
    }

}
