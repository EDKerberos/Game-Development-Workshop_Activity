using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class NpcChat : MonoBehaviour
{
    const string ApiUrl = "https://api.groq.com/openai/v1/chat/completions";

    [SerializeField] string apiKey;
    [SerializeField] string model = "llama-3.3-70b-versatile";
    [SerializeField][TextArea(3, 10)] string persona;
    [SerializeField] int maxTurns = 10;

    readonly List<ChatMessage> history = new();
    readonly List<string> log = new();
    string inputText = "";
    Vector2 scrollPosition;
    bool waitingForReply;

    [Serializable]
    struct ChatRequest
    {
        public string model;
        public ChatMessage[] messages;
    }

    [Serializable]
    struct ChatMessage
    {
        public string role;
        public string content;

        public ChatMessage(string role, string content)
        {
            this.role = role;
            this.content = content;
        }
    }

    [Serializable]
    struct ChatResponse
    {
        public ChatChoice[] choices;
    }

    [Serializable]
    struct ChatChoice
    {
        public ChatMessage message;
    }

    void OnGUI()
    {
        const float width = 420f;
        const float height = 320f;

        GUILayout.BeginArea(new Rect(10f, 10f, width, height), GUI.skin.box);

        scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));
        foreach (var line in log)
            GUILayout.Label(line, GUI.skin.label);
        GUILayout.EndScrollView();

        GUILayout.BeginHorizontal();
        inputText = GUILayout.TextField(inputText);
        GUI.enabled = !waitingForReply;
        if (GUILayout.Button("Send", GUILayout.Width(60f)))
            SendFromGui();
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.EndArea();
    }

    void SendFromGui()
    {
        var playerText = inputText.Trim();
        if (string.IsNullOrEmpty(playerText) || waitingForReply)
            return;

        inputText = "";
        AppendLog("You: " + playerText);
        waitingForReply = true;

        SendChat(
            playerText,
            reply =>
            {
                AppendLog("NPC: " + reply);
                waitingForReply = false;
            },
            error =>
            {
                AppendLog("Error: " + error);
                waitingForReply = false;
            });
    }

    void AppendLog(string line)
    {
        log.Add(line);
        scrollPosition.y = float.MaxValue;
    }

    public void SendChat(string userMessage, Action<string> onSuccess, Action<string> onError = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            onError?.Invoke("Groq API key is not set.");
            return;
        }

        if (string.IsNullOrWhiteSpace(userMessage))
        {
            onError?.Invoke("User message is empty.");
            return;
        }

        StartCoroutine(SendChatCoroutine(userMessage, onSuccess, onError));
    }

    IEnumerator SendChatCoroutine(string userMessage, Action<string> onSuccess, Action<string> onError)
    {
        var json = BuildRequestJson(userMessage);
        var bodyRaw = Encoding.UTF8.GetBytes(json);

        using var request = new UnityWebRequest(ApiUrl, "POST");
        request.uploadHandler = new UploadHandlerRaw(bodyRaw);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Authorization", "Bearer " + apiKey);

        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            onError?.Invoke(request.error + "\n" + request.downloadHandler.text);
            yield break;
        }

        var reply = ParseReply(request.downloadHandler.text);
        if (reply == null)
        {
            onError?.Invoke("No reply in choices[0].message.content.");
            yield break;
        }

        history.Add(new ChatMessage("user", userMessage));
        history.Add(new ChatMessage("assistant", reply));
        TrimHistory();

        onSuccess?.Invoke(reply);
    }

    void TrimHistory()
    {
        var maxMessages = maxTurns * 2;
        while (history.Count > maxMessages)
            history.RemoveAt(0);
    }

    string BuildRequestJson(string playerText)
    {
        var messages = new List<ChatMessage>(history.Count + 2)
        {
            new ChatMessage("system", persona)
        };
        messages.AddRange(history);
        messages.Add(new ChatMessage("user", playerText));

        var requestBody = new ChatRequest
        {
            model = model,
            messages = messages.ToArray()
        };

        return JsonUtility.ToJson(requestBody);
    }

    static string ParseReply(string responseJson)
    {
        var response = JsonUtility.FromJson<ChatResponse>(responseJson);
        if (response.choices == null || response.choices.Length == 0)
            return null;

        return response.choices[0].message.content;
    }
}
