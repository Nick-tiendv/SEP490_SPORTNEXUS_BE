using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class MasterDataService : IMasterDataService
    {
        private readonly IMasterDataRepository _repo;
        private readonly ApplicationDbContext _context;
        public MasterDataService(IMasterDataRepository repo, ApplicationDbContext context)
        {
            _repo = repo;
            _context = context;
        }

        public async Task<ApiResponse<IEnumerable<SportCategoryResponse>>> GetAllSportCategoriesAsync()
        {
            var data = (await _repo.GetAllSportCategoriesAsync()).ToList();
            var formats = await SportFormatService.BySportAsync(_context, data.Select(x => (x.Id, x.Name, x.ScoringRule)).ToList(), includeInactive: false);
            var sizes = await SportTeamFormats.FormatSizesAsync(_context, data.Select(x => x.Id).ToArray());
            var mapped = data.Select(x =>
            {
                var rule = SportScoringRules.EffectiveRule(x.ScoringRule, x.Name);
                var type = SportTypes.Effective(x.SportType, rule, x.Name);
                var formatSizes = sizes.GetValueOrDefault(x.Id);
                return new SportCategoryResponse
                {
                    Id = x.Id, Name = x.Name, RulesDescription = x.RulesDescription,
                    ScoringRule = rule, ScoringMode = SportScoringRules.ModeName(SportScoringRules.Resolve(rule, x.Name)), SportType = type,
                    DefaultSlotMinutes = x.DefaultSlotMinutes, MinTeamSize = x.MinTeamSize, MaxTeamSize = x.MaxTeamSize,
                    AllowedTeamSizes = SportTeamFormats.AllowedTeamSizes(rule, x.Name, type, formatSizes), IsTeamSport = type == SportTypes.Team,
                    MaxTeamMembers = SportTeamFormats.MaxTeamMembers(rule, x.Name, type, formatSizes, x.MaxTeamSize),
                    Scoring = SportScoringRules.Limits(SportScoringRules.Resolve(rule, x.Name)),
                    Formats = formats[x.Id]
                };
            });
            return new ApiResponse<IEnumerable<SportCategoryResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }

        public async Task<ApiResponse<IEnumerable<AmenityResponse>>> GetAllAmenitiesAsync()
        {
            var data = await _repo.GetAllAmenitiesAsync();
            var mapped = data.Select(x => new AmenityResponse { Id = x.Id, Name = x.Name, IconCode = x.IconCode });
            return new ApiResponse<IEnumerable<AmenityResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }

        public async Task<ApiResponse<IEnumerable<AreaOptionResponse>>> GetProvincesAsync()
        {
            var data = await _repo.GetProvincesAsync();
            var mapped = data.Select(x => new AreaOptionResponse { Code = x.Code, Name = x.Name });
            return new ApiResponse<IEnumerable<AreaOptionResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }

        public async Task<ApiResponse<IEnumerable<AreaOptionResponse>>> GetWardsAsync(string provinceCode)
        {
            var data = await _repo.GetWardsAsync(provinceCode);
            var mapped = data.Select(x => new AreaOptionResponse { Code = x.Code, Name = x.Name });
            return new ApiResponse<IEnumerable<AreaOptionResponse>> { StatusCode = 200, Message = "Success", Data = mapped };
        }
    }
}
