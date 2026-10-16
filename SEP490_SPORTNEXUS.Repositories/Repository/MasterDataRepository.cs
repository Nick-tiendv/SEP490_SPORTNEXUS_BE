using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Repositories.Repository
{
    public class MasterDataRepository : IMasterDataRepository
    {
        private readonly ApplicationDbContext _context;
        public MasterDataRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IEnumerable<SportCategory>> GetAllSportCategoriesAsync()
        {
            return await _context.SportCategories.Where(c => !c.IsDeleted).OrderBy(c => c.Name).ToListAsync();
        }

        public async Task<IEnumerable<Amenity>> GetAllAmenitiesAsync()
        {
            return await _context.Amenities.Where(a => !a.IsDeleted).OrderBy(a => a.Name).ToListAsync();
        }
    }
}
