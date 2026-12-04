using UnityEngine;
using UnityEngine.UI;

namespace Sputnik
{
    // Use the phone's existing map viewport, zoom, blue dot, pulse and navigation.
    // The local tile and GPS binding live with this chapter.
    [DefaultExecutionOrder(80)]
    public sealed class PineBendPhoneMap : MonoBehaviour
    {
        PineBendNight chapter;
        PhoneUI phone;
        ScrollRect map;
        RectTransform dot, pulse;
        Text placeName, placeDetail;
        Texture2D tile;
        bool atStation;

        void Start()
        {
            chapter = GetComponent<PineBendNight>();
            phone = GetComponent<PhoneUI>();
            var home = phone.Root.Find("Screen/Apps/Page_home");
            foreach (var label in home.GetComponentsInChildren<Text>(true))
                if (label.text == PhoneContent.DateLine) label.text = "Суббота, 6 декабря";
        }

        void LateUpdate()
        {
            if (!PhoneUI.IsOpen || phone.TopPage != "maps") return;
            if (!map || !map.gameObject.activeInHierarchy)
            {
                Bind(phone.Root.GetComponentInChildren<ScrollRect>());
                Locate();
            }
            Vector3 position = chapter.site.InverseTransformPoint(chapter.view.transform.position);
            var pixel = Project(position);
            Vector2 anchor = new Vector2(pixel.x / 1024f, 1f - pixel.y / 1024f);
            dot.anchorMin = dot.anchorMax = anchor;
            pulse.anchorMin = pulse.anchorMax = anchor;
            bool near = (new Vector2(position.x - 22f, position.z)).sqrMagnitude < 65f * 65f;
            if (near != atStation || string.IsNullOrEmpty(placeName.text))
            {
                atStation = near;
                placeName.text = near ? "Pine Bend" : "Лесная дорога";
                placeDetail.text = near ? "Заправка и магазин · вы здесь" : "Север Миннесоты · вы здесь";
            }
        }

        static Vector2 Project(Vector3 local)
        {
            const float pixelsPerMetre = 1024f / 7000f;
            return new Vector2((local.x + 3500f) * pixelsPerMetre, (1550f - local.z) * pixelsPerMetre);
        }

        void Locate()
        {
            phone.CenterMap(Project(chapter.site.InverseTransformPoint(chapter.view.transform.position)));
        }

        void Bind(ScrollRect viewport)
        {
            map = viewport;
            var page = viewport.transform.parent;
            if (!tile) tile = Resources.Load<Texture2D>("PineBendPhone/PineBendRoadMap");
            foreach (RectTransform item in viewport.content)
            {
                if (item.TryGetComponent<RawImage>(out var image)) image.texture = tile;
                else if (item.name == "N")
                {
                    if (item.childCount == 0) pulse = item;
                    else dot = item;
                }
                else item.gameObject.SetActive(false);
            }
            // Append to the stock "Я" action so its button feedback is retained.
            page.Find("Locate").GetComponent<Button>().onClick.AddListener(Locate);
            var captions = page.Find("Place").GetComponentsInChildren<Text>();
            placeName = captions[0];
            placeDetail = captions[1];
            placeName.text = string.Empty;
        }
    }
}
