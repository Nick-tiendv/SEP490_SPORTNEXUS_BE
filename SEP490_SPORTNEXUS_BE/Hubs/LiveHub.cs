using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Hubs
{
    /// <summary>
    /// Kênh công khai /hubs/live (không cần đăng nhập): khán giả, màn hình tại sân. Client gọi WatchTournament(id) khi mở trang live của giải,
    /// chỉ vào được giải công khai (đã duyệt, không khóa, không phải giải nội bộ). Sự kiện: TournamentLiveEvents
    /// </summary>
    public class LiveHub : Hub
    {
        public static string TournamentGroup(Guid tournamentId) => $"live:{tournamentId:N}";

        private readonly ITournamentService _tournaments;
        public LiveHub(ITournamentService tournaments) { _tournaments = tournaments; }

        /// <summary>false = giải không tồn tại hoặc không công khai</summary>
        public async Task<bool> WatchTournament(Guid tournamentId)
        {
            if (!await _tournaments.IsPublicTournamentAsync(tournamentId)) return false;
            await Groups.AddToGroupAsync(Context.ConnectionId, TournamentGroup(tournamentId));
            return true;
        }

        public Task UnwatchTournament(Guid tournamentId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, TournamentGroup(tournamentId));
    }

    /// <summary>Gửi sự kiện live tới người đang xem giải: kênh đăng nhập (NotificationHub.WatchEntity("Tournament", id)) và kênh công khai (LiveHub)</summary>
    public class SignalRTournamentLiveNotifier : ITournamentLiveNotifier
    {
        private readonly IHubContext<NotificationHub> _members;
        private readonly IHubContext<LiveHub> _public;
        private readonly ILogger<SignalRTournamentLiveNotifier> _logger;

        public SignalRTournamentLiveNotifier(IHubContext<NotificationHub> members, IHubContext<LiveHub> live, ILogger<SignalRTournamentLiveNotifier> logger)
        {
            _members = members;
            _public = live;
            _logger = logger;
        }

        public void Publish(Guid tournamentId, string eventName, object payload) => _ = Task.Run(async () =>
        {
            try
            {
                await _members.Clients.Group(NotificationHub.EntityGroup("Tournament", tournamentId)).SendAsync(eventName, payload);
                // Gợi ý gọi trận và sự cố là việc nội bộ của Ban tổ chức, không phát ra kênh công khai
                if (eventName is not (TournamentLiveEvents.MatchSuggested or TournamentLiveEvents.IncidentsChanged))
                    await _public.Clients.Group(LiveHub.TournamentGroup(tournamentId)).SendAsync(eventName, payload);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push {Event} failed", eventName);
            }
        });
    }
}
