using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Networking;
using TMPro;
using System.IO;

public class MatchGame : MonoBehaviour
{
    [Header("Игровая панель")]
    public GameObject gamePanel;

    [Header("Левые кнопки (ключи)")]
    public Button[] leftButtons;
    [Header("Правые кнопки (значения)")]
    public Button[] rightButtons;

    [Header("UI для загрузки таблицы")]
    public GameObject linkPanel;        // окно для ввода ссылки
    public TMP_InputField linkInput;    // поле ввода
    public Button loadButton;           // кнопка "Загрузить"
    public TextMeshProUGUI statusText;  // надпись статуса (напр. "Загрузка...")

    [Header("Настройки цветов")]
    public Color defaultColor = Color.white;
    public Color selectedColor = new Color(0.85f, 0.85f, 0.85f);
    public Color correctColor = new Color(0.6f, 1f, 0.6f);
    public Color wrongColor = new Color(1f, 0.5f, 0.5f);

    private string googleSheetUrl;
    private Dictionary<string, string> words = new Dictionary<string, string>();
    private Dictionary<string, string> currentRound = new Dictionary<string, string>();
    private HashSet<string> usedKeys = new HashSet<string>();
    private HashSet<string> matchedKeys = new HashSet<string>();
    private Dictionary<Button, string> buttonValues = new Dictionary<Button, string>();

    private string selectedLeft = null;
    private string selectedRight = null;

    private string savePath => Path.Combine(Application.persistentDataPath, "dictionary.json");

    void Start()
    {
        // Привязываем кнопку загрузки
        if (loadButton != null)
            loadButton.onClick.AddListener(OnLoadButtonPressed);

        // Проверяем, есть ли сохранённые данные
        if (File.Exists(savePath))
        {
            LoadFromLocalFile();
            InitGame();
        }
        else
        {
            ShowLinkPanel(true);
        }
    }

    void ShowLinkPanel(bool show)
    {
        if (linkPanel != null)
            linkPanel.SetActive(show);

        if (gamePanel != null)
            gamePanel.SetActive(!show);
    }

    void OnLoadButtonPressed()
    {
        string input = linkInput.text.Trim();

        if (string.IsNullOrEmpty(input))
        {
            statusText.text = "⚠️ Введите ссылку!";
            return;
        }

        // Преобразуем обычную ссылку в CSV
        googleSheetUrl = ConvertToCsvUrl(input);

        StartCoroutine(LoadDictionaryFromGoogleSheets(() =>
        {
            if (words.Count > 0)
            {
                SaveToLocalFile();
                ShowLinkPanel(false);
                InitGame();
            }
            else
            {
                statusText.text = "❌ Ошибка загрузки данных.";
            }
        }));
    }

    string ConvertToCsvUrl(string link)
    {
        // Извлекаем ID документа
        string id = "";
        try
        {
            int start = link.IndexOf("/d/") + 3;
            int end = link.IndexOf("/", start);
            id = link.Substring(start, end - start);
        }
        catch
        {
            Debug.LogError("Не удалось извлечь ID из ссылки");
        }
        return $"https://docs.google.com/spreadsheets/d/{id}/gviz/tq?tqx=out:csv";
    }

    IEnumerator LoadDictionaryFromGoogleSheets(System.Action onComplete)
    {
        statusText.text = "📡 Загрузка данных...";
        using (UnityWebRequest www = UnityWebRequest.Get(googleSheetUrl))
        {
            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                statusText.text = "❌ Ошибка сети: " + www.error;
                yield break;
            }

            ParseCsvToDictionary(www.downloadHandler.text);
            statusText.text = $"✅ Загружено {words.Count} пар.";
        }

        yield return new WaitForSeconds(1f);
        onComplete?.Invoke();
    }

    void ParseCsvToDictionary(string csv)
    {
        words.Clear();
        string[] lines = csv.Split('\n');
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] parts = line.Split(',');
            if (parts.Length < 2) continue;

            string key = parts[0].Trim();
            string value = parts[1].Trim();

            if (!words.ContainsKey(key))
                words.Add(key, value);
        }
    }

    void SaveToLocalFile()
    {
        string json = JsonUtility.ToJson(new SerializableDictionary(words), true);
        File.WriteAllText(savePath, json);
        Debug.Log($"💾 Словарь сохранён в {savePath}");
    }

    void LoadFromLocalFile()
    {
        string json = File.ReadAllText(savePath);
        var data = JsonUtility.FromJson<SerializableDictionary>(json);
        words = data.ToDictionary();
        Debug.Log($"📂 Загружено {words.Count} пар из сохранённого файла");
    }


    void InitGame()
    {
        matchedKeys.Clear();
        buttonValues.Clear();
        currentRound.Clear();

        if (usedKeys.Count >= words.Count)
        {
            usedKeys.Clear();
            Debug.Log("🔁 Все пары использованы. Новый цикл!");
        }

        SelectRandomUnusedPairs(5);

        List<string> keys = new List<string>(currentRound.Keys);
        List<string> values = new List<string>(currentRound.Values);
        Shuffle(keys);
        Shuffle(values);

        int count = Mathf.Min(leftButtons.Length, rightButtons.Length, keys.Count, values.Count);

        for (int i = 0; i < count; i++)
        {
            string key = keys[i];
            Button btn = leftButtons[i];
            SetButtonText(btn, key);
            buttonValues[btn] = key;
            btn.interactable = true;

            Button captured = btn;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnLeftClicked(captured));
        }

        for (int i = 0; i < count; i++)
        {
            string val = values[i];
            Button btn = rightButtons[i];
            SetButtonText(btn, val);
            buttonValues[btn] = val;
            btn.interactable = true;

            Button captured = btn;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnRightClicked(captured));
        }

        // 🟦 СБРАСЫВАЕМ ЦВЕТА ПЕРЕД НОВЫМ РАУНДОМ
        ResetButtonColors();
        Debug.Log("🟢 Новый раунд инициализирован.");
    }


    void SelectRandomUnusedPairs(int pairCount)
    {
        List<KeyValuePair<string, string>> available = new List<KeyValuePair<string, string>>();
        foreach (var pair in words)
        {
            if (!usedKeys.Contains(pair.Key))
                available.Add(pair);
        }

        Shuffle(available);
        int count = Mathf.Min(pairCount, available.Count);
        for (int i = 0; i < count; i++)
        {
            currentRound.Add(available[i].Key, available[i].Value);
            usedKeys.Add(available[i].Key);
        }
    }

    void CheckMatch(Button leftBtn, Button rightBtn)
{
    // ждём, пока выбраны обе стороны
    if (selectedLeft != null && selectedRight != null)
    {
        bool match = false;

        // ищем кнопки, которые нужно подсветить
        Button btnL = leftBtn ?? FindButtonByValue(selectedLeft);
        Button btnR = rightBtn ?? FindButtonByValue(selectedRight);

        if (currentRound.ContainsKey(selectedLeft) && currentRound[selectedLeft] == selectedRight)
        {
            match = true;
            matchedKeys.Add(selectedLeft);
            StartCoroutine(FlashColor(btnL, correctColor));
            StartCoroutine(FlashColor(btnR, correctColor));
            DisableMatched(selectedLeft, selectedRight);
        }
        else if (currentRound.ContainsKey(selectedRight) && currentRound[selectedRight] == selectedLeft)
        {
            match = true;
            matchedKeys.Add(selectedRight);
            StartCoroutine(FlashColor(btnL, correctColor));
            StartCoroutine(FlashColor(btnR, correctColor));
            DisableMatched(selectedRight, selectedLeft);
        }
        else
        {
            // ❌ неправильная пара
            StartCoroutine(FlashWrongPair(btnL, btnR));
        }

        if (match && matchedKeys.Count == currentRound.Count)
        {
            Debug.Log("🎉 Все пары найдены! Следующий раунд...");
            Invoke(nameof(InitGame), 1.2f);
        }

        selectedLeft = null;
        selectedRight = null;
    }
}


    void DisableMatched(string key, string value)
    {
        foreach (var kv in buttonValues)
        {
            if (kv.Value == key || kv.Value == value)
                kv.Key.interactable = false;
        }
    }

    void SetButtonText(Button btn, string text)
    {
        var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
        if (tmp != null)
        {
            tmp.text = text;
            return;
        }

        var uiText = btn.GetComponentInChildren<Text>();
        if (uiText != null)
        {
            uiText.text = text;
            return;
        }
    }

    void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    void OnLeftClicked(Button btn)
    {
        selectedLeft = buttonValues[btn];
        HighlightButton(btn, selectedColor);
        CheckMatch(btn, null);
    }

    void OnRightClicked(Button btn)
    {
        selectedRight = buttonValues[btn];
        HighlightButton(btn, selectedColor);
        CheckMatch(null, btn);
    }

    void HighlightButton(Button btn, Color color)
    {
        if (btn == null) return;
        if (!btn.interactable) return; // не трогаем уже подобранные кнопки
        var img = btn.GetComponent<Image>();
        if (img != null)
            img.color = color;
    }

    void ResetButtonColors()
{
    foreach (var kv in buttonValues)
    {
        var img = kv.Key.GetComponent<Image>();
        if (img != null)
            img.color = defaultColor;

        // возвращаем активность кнопкам
        kv.Key.interactable = true;
    }
}


    IEnumerator FlashColor(Button btn, Color color)
    {
        var img = btn.GetComponent<Image>();
        if (img != null)
            img.color = color;
        yield return new WaitForSeconds(0.2f);
        if (img != null && btn.interactable)
            img.color = defaultColor;
    }

    IEnumerator FlashWrongPair(Button btnL, Button btnR)
    {
        var imgL = btnL?.GetComponent<Image>();
        var imgR = btnR?.GetComponent<Image>();

        if (imgL != null) imgL.color = wrongColor;
        if (imgR != null) imgR.color = wrongColor;

        yield return new WaitForSeconds(0.2f);

        if (imgL != null) imgL.color = defaultColor;
        if (imgR != null) imgR.color = defaultColor;
    }

    Button FindButtonByValue(string value)
    {
        foreach (var kv in buttonValues)
        {
            if (kv.Value == value)
                return kv.Key;
        }
        return null;
    }


    // Вспомогательный класс для сериализации Dictionary
    [System.Serializable]
    public class SerializableDictionary
    {
        public List<string> keys = new List<string>();
        public List<string> values = new List<string>();

        public SerializableDictionary() { }

        public SerializableDictionary(Dictionary<string, string> dict)
        {
            foreach (var kv in dict)
            {
                keys.Add(kv.Key);
                values.Add(kv.Value);
            }
        }

        public Dictionary<string, string> ToDictionary()
        {
            Dictionary<string, string> dict = new Dictionary<string, string>();
            for (int i = 0; i < keys.Count; i++)
            {
                if (!dict.ContainsKey(keys[i]))
                    dict.Add(keys[i], values[i]);
            }
            return dict;
        }
    }
}
