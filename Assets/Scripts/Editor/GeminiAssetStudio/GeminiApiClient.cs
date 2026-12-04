using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace Glitchborn.Editor.GeminiAssetStudio
{
    public sealed class GeminiImageResult
    {
        public byte[] ImageBytes { get; set; }
        public string MimeType { get; set; }
        public string TextNote { get; set; }
        public string InteractionId { get; set; }
    }

    public sealed class GeminiAudioResult
    {
        public byte[] AudioBytes { get; set; }
        public string MimeType { get; set; }
        public string InteractionId { get; set; }
    }

    /// <summary>
    /// Unity Editor client for the Gemini Interactions REST API.
    /// Supports image generation/editing (Nano Banana 2.1) and expressive TTS (Gemini 3.8 TTS).
    /// </summary>
    public sealed class GeminiApiClient
    {
        public const string InteractionsEndpoint = "https://generativelanguage.googleapis.com/v1beta/interactions";
        public const string ApiKeyPrefKey = "Glitchborn.GeminiAssetStudio.ApiKey";
        public const string ApiRevisionHeader = "2026-05-20";

        public const string DefaultImageModel = "gemini-nano-banana-2.1";
        public const string DefaultTtsModel = "gemini-3.8-flash-tts";

        public string ResolveApiKey()
        {
            string storedKey = EditorPrefs.GetString(ApiKeyPrefKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(storedKey))
            {
                return storedKey.Trim();
            }

            string envKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            return string.IsNullOrWhiteSpace(envKey) ? string.Empty : envKey.Trim();
        }

        public bool IsUsingEnvironmentKey()
        {
            string storedKey = EditorPrefs.GetString(ApiKeyPrefKey, string.Empty);
            return string.IsNullOrWhiteSpace(storedKey) &&
                   !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY"));
        }

        public void SaveApiKey(string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                EditorPrefs.DeleteKey(ApiKeyPrefKey);
                return;
            }

            EditorPrefs.SetString(ApiKeyPrefKey, apiKey.Trim());
        }

        public void ClearApiKey()
        {
            EditorPrefs.DeleteKey(ApiKeyPrefKey);
        }

        /// <summary>
        /// Generates or edits an image via the Gemini Interactions API (Nano Banana 2.1 / Pro / Lite).
        /// </summary>
        public async Task<GeminiImageResult> GenerateImageAsync(
            string prompt,
            string model = DefaultImageModel,
            string aspectRatio = "1:1",
            string imageSize = "1K",
            byte[] referenceImageBytes = null,
            string referenceMimeType = "image/png",
            CancellationToken cancellationToken = default)
        {
            string apiKey = RequireApiKey();
            if (string.IsNullOrWhiteSpace(prompt))
            {
                throw new ArgumentException("Image prompt cannot be empty.", nameof(prompt));
            }

            var inputParts = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["type"] = "text",
                    ["text"] = prompt.Trim()
                }
            };

            if (referenceImageBytes != null && referenceImageBytes.Length > 0)
            {
                inputParts.Add(new Dictionary<string, object>
                {
                    ["type"] = "image",
                    ["mime_type"] = string.IsNullOrWhiteSpace(referenceMimeType) ? "image/png" : referenceMimeType,
                    ["data"] = Convert.ToBase64String(referenceImageBytes)
                });
            }

            var responseFormat = new Dictionary<string, object>
            {
                ["type"] = "image"
            };
            if (!string.IsNullOrWhiteSpace(aspectRatio))
            {
                responseFormat["aspect_ratio"] = aspectRatio;
            }
            if (!string.IsNullOrWhiteSpace(imageSize))
            {
                responseFormat["image_size"] = imageSize;
            }

            var payload = new Dictionary<string, object>
            {
                ["model"] = string.IsNullOrWhiteSpace(model) ? DefaultImageModel : model,
                ["input"] = inputParts,
                ["response_format"] = responseFormat,
                ["store"] = false
            };

            JObject response = await PostInteractionAsync(payload, apiKey, includeApiRevision: true, cancellationToken);
            return ParseImageResponse(response);
        }

        /// <summary>
        /// Synthesizes expressive single-speaker WAV audio via Gemini 3.8 TTS on the Interactions API.
        /// </summary>
        public async Task<GeminiAudioResult> GenerateSpeechAsync(
            string transcript,
            string styleInstruction,
            string voice = "Charon",
            string model = DefaultTtsModel,
            CancellationToken cancellationToken = default)
        {
            string apiKey = RequireApiKey();
            if (string.IsNullOrWhiteSpace(transcript))
            {
                throw new ArgumentException("Speech transcript cannot be empty.", nameof(transcript));
            }

            var textContent = new Dictionary<string, object>
            {
                ["type"] = "text",
                ["text"] = transcript.Trim()
            };

            if (!string.IsNullOrWhiteSpace(styleInstruction))
            {
                textContent["annotations"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "speech_metadata",
                        ["style"] = styleInstruction.Trim()
                    }
                };
            }

            var payload = new Dictionary<string, object>
            {
                ["model"] = string.IsNullOrWhiteSpace(model) ? DefaultTtsModel : model,
                ["input"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "user_input",
                        ["content"] = new object[] { textContent }
                    }
                },
                ["response_format"] = new Dictionary<string, object>
                {
                    ["type"] = "audio",
                    ["mime_type"] = "audio/wav"
                },
                ["generation_config"] = new Dictionary<string, object>
                {
                    ["speech_config"] = new object[]
                    {
                        new Dictionary<string, object>
                        {
                            ["voice"] = string.IsNullOrWhiteSpace(voice) ? "Charon" : voice
                        }
                    }
                },
                ["store"] = false
            };

            JObject response = await PostInteractionAsync(payload, apiKey, includeApiRevision: false, cancellationToken);
            return ParseAudioResponse(response);
        }

        private string RequireApiKey()
        {
            string apiKey = ResolveApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    "No Gemini API key configured. Enter your API key at the top of Gemini Asset Studio or set the GEMINI_API_KEY environment variable.");
            }
            return apiKey;
        }

        private static async Task<JObject> PostInteractionAsync(
            Dictionary<string, object> payload,
            string apiKey,
            bool includeApiRevision,
            CancellationToken cancellationToken)
        {
            string jsonBody = JsonConvert.SerializeObject(payload);
            byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);

            using var request = new UnityWebRequest(InteractionsEndpoint, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(bodyBytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 120;

            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("x-goog-api-key", apiKey);
            if (includeApiRevision)
            {
                request.SetRequestHeader("Api-Revision", ApiRevisionHeader);
            }

            var tcs = new TaskCompletionSource<UnityWebRequest.Result>();
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            operation.completed += _ => tcs.TrySetResult(request.result);

            using CancellationTokenRegistration registration = cancellationToken.Register(() =>
            {
                request.Abort();
                tcs.TrySetCanceled(cancellationToken);
            });

            UnityWebRequest.Result result = await tcs.Task;
            string responseText = request.downloadHandler?.text ?? string.Empty;

            if (result != UnityWebRequest.Result.Success)
            {
                string detail = ExtractErrorMessage(responseText);
                string message = string.IsNullOrWhiteSpace(detail)
                    ? $"HTTP {request.responseCode}: {request.error}"
                    : $"HTTP {request.responseCode}: {detail}";
                throw new InvalidOperationException(message);
            }

            if (string.IsNullOrWhiteSpace(responseText))
            {
                throw new InvalidOperationException("Gemini API returned an empty response body.");
            }

            return JObject.Parse(responseText);
        }

        private static GeminiImageResult ParseImageResponse(JObject response)
        {
            string base64Data = null;
            string mimeType = "image/png";
            var notes = new StringBuilder();

            if (response["steps"] is JArray steps)
            {
                foreach (JToken step in steps)
                {
                    if (!string.Equals(step["type"]?.ToString(), "model_output", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (step["content"] is not JArray contentArray)
                    {
                        continue;
                    }

                    foreach (JToken part in contentArray)
                    {
                        string partType = part["type"]?.ToString();
                        if (string.Equals(partType, "image", StringComparison.Ordinal))
                        {
                            string data = part["data"]?.ToString();
                            if (!string.IsNullOrEmpty(data))
                            {
                                base64Data = data;
                                mimeType = part["mime_type"]?.ToString() ?? "image/png";
                            }
                        }
                        else if (string.Equals(partType, "text", StringComparison.Ordinal))
                        {
                            string text = part["text"]?.ToString();
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                if (notes.Length > 0) notes.AppendLine();
                                notes.Append(text.Trim());
                            }
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(base64Data))
            {
                string extra = notes.Length > 0 ? $" Model note: {notes}" : string.Empty;
                throw new InvalidOperationException($"No image data was returned by Gemini.{extra}");
            }

            return new GeminiImageResult
            {
                ImageBytes = Convert.FromBase64String(base64Data),
                MimeType = mimeType,
                TextNote = notes.ToString(),
                InteractionId = response["id"]?.ToString() ?? string.Empty
            };
        }

        private static GeminiAudioResult ParseAudioResponse(JObject response)
        {
            string base64Data = null;
            string mimeType = "audio/wav";

            if (response["steps"] is JArray steps)
            {
                foreach (JToken step in steps)
                {
                    if (!string.Equals(step["type"]?.ToString(), "model_output", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (step["content"] is not JArray contentArray)
                    {
                        continue;
                    }

                    foreach (JToken part in contentArray)
                    {
                        if (string.Equals(part["type"]?.ToString(), "audio", StringComparison.Ordinal))
                        {
                            string data = part["data"]?.ToString();
                            if (!string.IsNullOrEmpty(data))
                            {
                                base64Data = data;
                                mimeType = part["mime_type"]?.ToString() ?? "audio/wav";
                            }
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(base64Data))
            {
                throw new InvalidOperationException("No audio data was returned by Gemini TTS.");
            }

            return new GeminiAudioResult
            {
                AudioBytes = Convert.FromBase64String(base64Data),
                MimeType = mimeType,
                InteractionId = response["id"]?.ToString() ?? string.Empty
            };
        }

        private static string ExtractErrorMessage(string responseText)
        {
            if (string.IsNullOrWhiteSpace(responseText))
            {
                return string.Empty;
            }

            try
            {
                JObject json = JObject.Parse(responseText);
                string message = json["error"]?["message"]?.ToString();
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return message;
                }
            }
            catch (JsonException)
            {
                // Fall back to truncated raw response text.
            }

            return responseText.Length > 300 ? responseText.Substring(0, 300) + "..." : responseText;
        }
    }
}
