using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class CommunityService : ICommunityService
    {
        private readonly ApplicationDbContext _context;

        public CommunityService(ApplicationDbContext context) { _context = context; }

        public async Task<ApiResponse<object?>> CreatePostAsync(Guid authorId, string content, List<string> mediaUrls)
        {
            var post = new CommunityPost { Id = Guid.NewGuid(), AuthorId = authorId, Content = content, MediaUrls = mediaUrls };
            _context.CommunityPosts.Add(post);
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 201, Message = "Post created" };
        }

        public async Task<ApiResponse<object?>> CommentOnPostAsync(Guid userId, Guid postId, string content)
        {
            var comment = new PostComment { Id = Guid.NewGuid(), PostId = postId, UserId = userId, Content = content };
            _context.PostComments.Add(comment);
            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 201, Message = "Comment added" };
        }
    }
}