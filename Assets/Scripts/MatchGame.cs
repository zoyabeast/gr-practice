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
    public GameObject linkPanel;
    public TMP_InputField linkInput;
    public Button loadButton;
    public TextMeshProUGUI statusText;

    [Header("Настройки цветов")]
    public Color defaultColor = Color.white;
    public Color selectedColor = new Color(0.85f, 0.85f, 0.85f);
    public Color correctColor = new Color(0.6f, 1f, 0.6f);
    public Color wrongColor = new Color(1f, 0.5f, 0.5f);

    private string googleSheetUrl;

    // Мультисловарь: ключ -> список значений
    private Dictionary<string, List<string>> words = new Dictionary<string, List<string>>();

    // Текущий раунд как список пар
    private List<KeyValuePair<string, string>> currentRound = new List<KeyValuePair<string, string>>();

    private HashSet<string> matchedKeys = new HashSet<string>();
    private Dictionary<Button, string> buttonValues = new Dictionary<Button, string>();

    private string selectedLeft = null;
    private string selectedRight = null;

    private string savePath => Path.Combine(Application.persistentDataPath, "dictionary.json");
    private string lastLinkPath => Path.Combine(Application.persistentDataPath, "last_link.txt");

    void Start()
    {
        if (loadButton != null)
            loadButton.onClick.AddListener(OnLoadButtonPressed);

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
        input = input.Replace("Google Sheets Link...", string.Empty);

        if (string.IsNullOrEmpty(input))
        {
            string savedLinkPath = Path.Combine(Application.persistentDataPath, "last_link.txt");
            if (File.Exists(savedLinkPath))
            {
                input = File.ReadAllText(savedLinkPath).Trim();
                Debug.Log($"📂 Используем сохранённую ссылку: {input}");
            }
            else
            {
                statusText.text = "⚠️ Введите ссылку!";
                return;
            }
        }

        googleSheetUrl = ConvertToCsvUrl(input);

        if (string.IsNullOrEmpty(googleSheetUrl))
        {
            statusText.text = "❌ Ошибка: не удалось получить ссылку CSV.";
            return;
        }

        File.WriteAllText(Path.Combine(Application.persistentDataPath, "last_link.txt"), input);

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
        if (string.IsNullOrWhiteSpace(link)) return null;

        if (link.Contains("gviz/tq") || link.Contains("export?format=csv")) return link;

        if (!link.Contains("docs.google.com/spreadsheets")) return null;

        try
        {
            System.Text.RegularExpressions.Match match =
                System.Text.RegularExpressions.Regex.Match(link, @"spreadsheets/d/([a-zA-Z0-9-_]+)");

            if (!match.Success) return null;

            string id = match.Groups[1].Value;
            string csvUrl = $"https://docs.google.com/spreadsheets/d/{id}/gviz/tq?tqx=out:csv";
            return csvUrl.Trim();
        }
        catch
        {
            return null;
        }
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
            statusText.text = $"✅ Загружено {CountTotalPairs()} пар.";
        }

        yield return new WaitForSeconds(0.5f);
        onComplete?.Invoke();
    }

    void ParseCsvToDictionary(string csv)
    {
        words.Clear();
        string[] lines = csv.Split('\n');

        foreach (var lineRaw in lines)
        {
            string line = lineRaw.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            string[] parts = line.Split(',');
            if (parts.Length < 2) continue;

            string key = parts[0].Trim().Trim('"');
            string value = parts[1].Trim().Trim('"');

            if (!words.ContainsKey(key)) words[key] = new List<string>();
            words[key].Add(value);
        }

        Debug.Log($"📘 Загружено {CountTotalPairs()} пар слов без кавычек");
    }

    int CountTotalPairs()
    {
        int count = 0;
        foreach (var kv in words) count += kv.Value.Count;
        return count;
    }

    void SaveToLocalFile()
    {
        string json = JsonUtility.ToJson(new SerializableMultiDictionary(words), true);
        File.WriteAllText(savePath, json);
        Debug.Log($"💾 Словарь сохранён в {savePath}");
    }

    void LoadFromLocalFile()
    {
        string json = File.ReadAllText(savePath);
        var data = JsonUtility.FromJson<SerializableMultiDictionary>(json);
        words = data.ToDictionary();
        Debug.Log($"📂 Загружено {CountTotalPairs()} пар из сохранённого файла");
    }

    void InitGame()
    {
        matchedKeys.Clear();
        buttonValues.Clear();
        currentRound.Clear();

        // Выбираем 5 случайных пар для раунда
        SelectRandomPairs(5);

        List<string> keys = new List<string>();
        List<string> values = new List<string>();
        foreach (var kv in currentRound)
        {
            keys.Add(kv.Key);
            values.Add(kv.Value);
        }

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

        ResetButtonColors();
    }

    void SelectRandomPairs(int pairCount)
    {
        currentRound.Clear();

        // Получаем список всех ключей
        List<string> allKeys = new List<string>(words.Keys);

        // Если ключей меньше чем нужно пар — берём максимум
        int count = Mathf.Min(pairCount, allKeys.Count);

        // Перемешиваем ключи
        Shuffle(allKeys);

        for (int i = 0; i < count; i++)
        {
            string key = allKeys[i];

            List<string> vals = words[key];
            if (vals.Count == 0) continue;

            // выбираем случайное значение из списка
            string value = vals[Random.Range(0, vals.Count)];

            currentRound.Add(new KeyValuePair<string, string>(key, value));
        }

        Debug.Log("🎯 Сформирован раунд: " + currentRound.Count + " уникальных ключей");
    }
    bool CompareKeys(string keyLeft, string keyRight)
    {
        if (keyLeft == "αυτός" && (keyRight == "αυτή" || keyRight == "αυτό"))
        {
            return true;
        }

        if (keyLeft == "αυτή" && (keyRight == "αυτός" || keyRight == "αυτό"))
        {
            return true;
        }

        if (keyLeft == "αυτό" && (keyRight == "αυτός" || keyRight == "αυτή"))
        {
            return true;
        }



        if (keyLeft == "αυτοί" && (keyRight == "αυτές" || keyRight == "αυτά"))
        {
            return true;
        }

        if (keyLeft == "αυτές" && (keyRight == "αυτοί" || keyRight == "αυτά"))
        {
            return true;
        }

        if (keyLeft == "αυτά" && (keyRight == "αυτοί" || keyRight == "αυτές"))
        {
            return true;
        }

        return keyLeft == keyRight;
    }

    void CheckMatch(Button leftBtn, Button rightBtn)
    {
        if (selectedLeft != null && selectedRight != null)
        {
            Button btnL = leftBtn ?? FindButtonByValue(selectedLeft);
            Button btnR = rightBtn ?? FindButtonByValue(selectedRight);

            bool correct = false;
            foreach (var kv in currentRound)
            {
                if ((CompareKeys(kv.Key, selectedLeft) && kv.Value == selectedRight) ||
                    (CompareKeys(kv.Key, selectedRight) && kv.Value == selectedLeft))
                {
                    correct = true;
                    break;
                }
            }

            if (correct)
            {
                matchedKeys.Add(selectedLeft);
                matchedKeys.Add(selectedRight);
                StartCoroutine(FlashColor(btnL, correctColor));
                StartCoroutine(FlashColor(btnR, correctColor));
                DisableMatched(selectedLeft, selectedRight);
            }
            else
            {
                StartCoroutine(FlashWrongPair(btnL, btnR));
            }

            if (matchedKeys.Count >= currentRound.Count * 2)
            {
                Invoke(nameof(InitGame), 1f);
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
        if (tmp != null) tmp.text = text;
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
        if (btn == null || !btn.interactable) return;
        var img = btn.GetComponent<Image>();
        if (img != null) img.color = color;
    }

    void ResetButtonColors()
    {
        foreach (var kv in buttonValues)
        {
            var img = kv.Key.GetComponent<Image>();
            if (img != null) img.color = defaultColor;
            kv.Key.interactable = true;
        }
    }

    IEnumerator FlashColor(Button btn, Color color)
    {
        var img = btn.GetComponent<Image>();
        if (img != null) img.color = color;
        yield return new WaitForSeconds(0.2f);
        if (img != null && btn.interactable) img.color = defaultColor;
    }

    IEnumerator FlashWrongPair(Button btnL, Button btnR)
    {
        if (btnL != null) btnL.GetComponent<Image>().color = wrongColor;
        if (btnR != null) btnR.GetComponent<Image>().color = wrongColor;
        yield return new WaitForSeconds(0.2f);
        if (btnL != null) btnL.GetComponent<Image>().color = defaultColor;
        if (btnR != null) btnR.GetComponent<Image>().color = defaultColor;
    }

    Button FindButtonByValue(string value)
    {
        foreach (var kv in buttonValues)
            if (kv.Value == value) return kv.Key;
        return null;
    }

    [System.Serializable]
    public class SerializableMultiDictionary
    {
        public List<string> keys = new List<string>();
        public List<string> values = new List<string>();

        public SerializableMultiDictionary() { }

        public SerializableMultiDictionary(Dictionary<string, List<string>> dict)
        {
            foreach (var kv in dict)
            {
                foreach (var val in kv.Value)
                {
                    keys.Add(kv.Key);
                    values.Add(val);
                }
            }
        }

        public Dictionary<string, List<string>> ToDictionary()
        {
            Dictionary<string, List<string>> dict = new Dictionary<string, List<string>>();
            for (int i = 0; i < keys.Count; i++)
            {
                if (!dict.ContainsKey(keys[i])) dict[keys[i]] = new List<string>();
                dict[keys[i]].Add(values[i]);
            }
            return dict;
        }
    }
}
