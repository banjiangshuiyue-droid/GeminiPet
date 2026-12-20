using System;
using System.Collections.Generic;

namespace GeminiPet.AI
{
    public sealed class ChatTurn
    {
        public required string Role { get; init; } // "user" or "assistant"
        public required string Text { get; init; }
        public bool HadImage { get; init; }
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    }

    public sealed class BubbleHistoryItem
    {
        public required string PromptSummary { get; init; }
        public required string ReplyMarkdown { get; init; }
        public DateTime TimestampLocal { get; init; } = DateTime.Now;
    }

    /// <summary>
    /// Lightweight sliding-window short-term conversation memory + browseable reply history.
    /// Images are never stored as base64 in history so follow-up turns stay fast and token-efficient.
    /// </summary>
    public sealed class ConversationMemory
    {
        private readonly List<ChatTurn> _turns = new List<ChatTurn>();
        private readonly List<BubbleHistoryItem> _replyHistory = new List<BubbleHistoryItem>();
        private readonly int _maxReplyHistory;
        private readonly TimeSpan _idleTimeout;

        public ConversationMemory(int maxReplyHistory = 20, TimeSpan? idleTimeout = null)
        {
            _maxReplyHistory = Math.Max(1, maxReplyHistory);
            _idleTimeout = idleTimeout ?? TimeSpan.FromMinutes(15);
        }

        public int TurnPairCount => _turns.Count / 2;
        public int ReplyHistoryCount => _replyHistory.Count;

        public IReadOnlyList<ChatTurn> GetContextSnapshot(int maxTurnPairs, DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            if (_turns.Count > 0 && (now - _turns[^1].TimestampUtc) > _idleTimeout)
            {
                _turns.Clear();
                return Array.Empty<ChatTurn>();
            }

            if (maxTurnPairs <= 0) return Array.Empty<ChatTurn>();

            int maxMessages = maxTurnPairs * 2;
            if (_turns.Count <= maxMessages)
            {
                return _turns.ToArray();
            }

            return _turns.GetRange(_turns.Count - maxMessages, maxMessages);
        }

        public void RecordExchange(
            string userText,
            bool hadImage,
            string assistantReply,
            int maxTurnPairs,
            DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            string storedUser = hadImage ? $"[附带了一张截图] {userText}" : userText;

            if (maxTurnPairs > 0)
            {
                _turns.Add(new ChatTurn
                {
                    Role = "user",
                    Text = storedUser,
                    HadImage = hadImage,
                    TimestampUtc = now
                });
                _turns.Add(new ChatTurn
                {
                    Role = "assistant",
                    Text = assistantReply,
                    HadImage = false,
                    TimestampUtc = now
                });

                int maxMessages = maxTurnPairs * 2;
                if (_turns.Count > maxMessages)
                {
                    _turns.RemoveRange(0, _turns.Count - maxMessages);
                }
            }

            string summary = userText.Length > 40 ? userText.Substring(0, 40) + "…" : userText;
            _replyHistory.Add(new BubbleHistoryItem
            {
                PromptSummary = hadImage ? "📷 " + summary : summary,
                ReplyMarkdown = assistantReply,
                TimestampLocal = DateTime.Now
            });
            if (_replyHistory.Count > _maxReplyHistory)
            {
                _replyHistory.RemoveAt(0);
            }
        }

        public BubbleHistoryItem? GetReplyAt(int index)
        {
            if (index < 0 || index >= _replyHistory.Count) return null;
            return _replyHistory[index];
        }

        public void ClearContext()
        {
            _turns.Clear();
        }
    }
}
