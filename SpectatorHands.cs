using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;
using static Orphans.HandState;

namespace Orphans;

internal sealed partial class Game
{
    Transform handRoot;
    Transform[] handSlots = Array.Empty<Transform>();
    Image[] prompts;
    Image[] promptCopies;
    HandDisplay firstLeft, firstRight;

    void InitializeHands(handObjectMoves hands)
    {
        if (hands)
        {
            handRoot = hands.transform;
            handSlots = Enumerable.Range(0, handRoot.childCount).Select(i => handRoot.GetChild(i))
                .OrderBy(t => t.name, StringComparer.Ordinal).Take(59).ToArray();
            IndexHands();
        }
        prompts = new[] { end.mittPrick, vehicle ? vehicle.pickupButton : null, vehicle ? vehicle.openDoorButton : null }
            .Select(go => go ? go.GetComponent<Image>() : null).ToArray();
        promptCopies = new Image[prompts.Length];
    }

    ushort CapturePrompts()
    {
        ushort bits = 0;
        for (int i = 0; i < prompts.Length; i++)
            if (prompts[i] && prompts[i].isActiveAndEnabled) bits |= (ushort)(1 << i);
        return bits;
    }

    void ClearHands()
    {
        foreach (var hand in new[] { firstLeft, firstRight })
            if (hand != null && hand.Root) { hand.Root.SetActive(false); U.Destroy(hand.Root); }
        firstLeft = firstRight = null;
        if (promptCopies == null) return;
        for (int i = 0; i < prompts.Length; i++)
        {
            if (prompts[i] && promptCopies[i]) prompts[i].canvasRenderer.SetAlpha(promptAlpha[i]);
            if (promptCopies[i]) U.Destroy(promptCopies[i].gameObject);
            promptCopies[i] = null;
        }
    }
    readonly float[] promptAlpha = new float[3];
    void ShowHands(Pose pose)
    {
        for (int i = 0; i < prompts.Length; i++)
        {
            var original = prompts[i];
            if (!original) continue;
            if (!promptCopies[i])
            {
                promptAlpha[i] = original.canvasRenderer.GetAlpha();
                var go = new GameObject("OrphansReticle");
                var rt = go.AddComponent<RectTransform>();
                rt.SetParent(original.transform.parent, false);
                rt.anchorMin = original.rectTransform.anchorMin;
                rt.anchorMax = original.rectTransform.anchorMax;
                rt.sizeDelta = original.rectTransform.sizeDelta;
                rt.pivot = original.rectTransform.pivot;
                rt.anchoredPosition = original.rectTransform.anchoredPosition;
                rt.localScale = original.rectTransform.localScale;
                go.AddComponent<CanvasRenderer>();
                var copy = promptCopies[i] = go.AddComponent<Image>();
                copy.sprite = original.sprite;
                copy.color = original.color;
                copy.raycastTarget = false;
            }
            original.canvasRenderer.SetAlpha(0);
            promptCopies[i].enabled = (pose.Prompt & (1 << i)) != 0;
        }
        var equipment = Equipment(pose);
        if (firstLeft != null || (equipment & LeftItems) != 0)
            (firstLeft ??= new HandDisplay(view.transform)).Set(this,equipment & LeftItems,true);
        if (firstRight != null || (equipment & ~LeftItems) != 0)
            (firstRight ??= new HandDisplay(view.transform)).Set(this,equipment & ~LeftItems,true);
        if (firstRight == null) return;
        // The rifle of the player who is watched kicks and is loaded as they see it themselves.
        if ((equipment & HandRifle) != 0 && Grandpa.Current?.Rifle is { } rifle) rifle.Follow(firstRight.Root.transform);
        else firstRight.Root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }
}
