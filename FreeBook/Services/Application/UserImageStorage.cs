using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Stores and removes the avatar files used by the admin accounts screen.
    /// Extracted from the controller so file-system concerns stay out of HTTP code.
    /// </summary>
    public sealed class UserImageStorage
    {
        private readonly ILogger<UserImageStorage> _logger;

        public UserImageStorage(ILogger<UserImageStorage> logger)
        {
            _logger = logger;
        }

        /// <summary>Validates and stores an uploaded avatar; returns the generated name.</summary>
        public async Task<Result<string>> SaveAsync(IFormFile file, string? userId)
        {
            var extension = Path.GetExtension(file.FileName);
            if (!Helper.AllowedImageExtensions.Contains(extension) ||
                file.Length > Helper.MaxImageSizeBytes)
            {
                return Result.Failure<string>(ErrorCodes.CoverImageInvalid, "Invalid image");
            }

            var newName = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
            var uploadDirectory = Path.Combine("wwwroot", Helper.PathSaveImageUser);
            Directory.CreateDirectory(uploadDirectory);

            try
            {
                await using var fileStream = new FileStream(
                    Path.Combine(uploadDirectory, newName),
                    FileMode.Create);
                await file.CopyToAsync(fileStream);
                return Result.Success(newName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save image for user {UserId}", userId);
                Delete(newName);
                return Result.Failure<string>(ErrorCodes.CoverImageInvalid, "Failed to save image");
            }
        }

        /// <summary>Deletes a stored avatar file, ignoring empty or legacy ids.</summary>
        public void Delete(string? imageName)
        {
            if (string.IsNullOrWhiteSpace(imageName) || imageName == Guid.Empty.ToString())
                return;

            // Stored names are generated GUIDs, but only ever touch a file name inside
            // the avatar directory.
            var fileName = Path.GetFileName(imageName);
            if (string.IsNullOrWhiteSpace(fileName))
                return;

            var imagePath = Path.Combine("wwwroot", Helper.PathSaveImageUser, fileName);
            if (File.Exists(imagePath))
                File.Delete(imagePath);
        }
    }
}
