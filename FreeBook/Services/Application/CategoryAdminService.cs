using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Resources;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the admin categories screen: read-model assembly, duplicate-name
    /// guard, create/update split, and audit-log persistence so the controller only
    /// binds the form and reports the result.
    /// </summary>
    public sealed class CategoryAdminService
    {
        private readonly IServiceRepository<CategoryDto, CategoryCommand> _categories;
        private readonly IServiceRepositoryLog<LogCategoryDto> _categoryLog;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private readonly IFlashMessageService _flash;

        public CategoryAdminService(
            IServiceRepository<CategoryDto, CategoryCommand> categories,
            IServiceRepositoryLog<LogCategoryDto> categoryLog,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _categories = categories;
            _categoryLog = categoryLog;
            _localizer = localizer;
            _flash = flash;
        }

        public async Task<CategoryViewModel> GetPageAsync()
        {
            var categoriesResult = await _categories.GetAllAsync();
            var logResult = await _categoryLog.GetAllAsync();

            return new CategoryViewModel
            {
                Categories = categoriesResult.IsSuccess ? categoriesResult.Value ?? new List<CategoryDto>() : new List<CategoryDto>(),
                LogCategories = logResult.IsSuccess ? logResult.Value ?? new List<LogCategoryDto>() : new List<LogCategoryDto>(),
                NewCategory = new NewCategory()
            };
        }

        public async Task<Result> DeleteAsync(Guid id, string userId)
        {
            if (!Guid.TryParse(userId, out var parsedUserId))
                return Result.Failure(ErrorCodes.UserRequired, "User required");

            var deleteResult = await _categories.DeleteAsync(id);
            var logResult = await _categoryLog.DeleteAsync(id, parsedUserId);

            if (deleteResult.IsSuccess && logResult.IsSuccess)
                return Result.Success();

            return Result.Failure(deleteResult.Error?.Code ?? logResult.Error?.Code ?? ErrorCodes.DeleteError, "Delete failed");
        }

        public async Task<Result> DeleteLogAsync(Guid id)
        {
            return await _categoryLog.DeleteLogAsync(id);
        }

        public async Task SaveAsync(CategoryViewModel model, string userId)
        {
            var isCreate = model.NewCategory.Id == Guid.Empty;

            if (isCreate)
            {
                var findResult = await _categories.FindByAsync(model.NewCategory.Name);
                if (findResult.IsSuccess && findResult.Value != null)
                {
                    _flash.Error(Text("lbNotSave"), Text("lbMsgDupplicateNameCategory"));
                    return;
                }

                var saveResult = await _categories.SaveAsync(model.NewCategory);
                var logResult = await _categoryLog.SaveAsync(model.NewCategory.Id, Guid.Parse(userId));

                if (saveResult.IsSuccess && logResult.IsSuccess)
                    _flash.Success(Text("lbSave"), Text("lbSaveMsgCategory"));
                else
                    _flash.Error(Text("lbNotSave"), Text("lbMsgNotSaveCategory"));
            }
            else
            {
                var saveResult = await _categories.SaveAsync(model.NewCategory, model.NewCategory.Id);
                var logResult = await _categoryLog.UpdateAsync(model.NewCategory.Id, Guid.Parse(userId));

                if (saveResult.IsSuccess && logResult.IsSuccess)
                    _flash.Success(Text("lbUpdate"), Text("lbUpdateMsgCategory"));
                else
                    _flash.Error(Text("lbNotUpdate"), Text("lbMsgNotUpdateCategory"));
            }
        }

        private string Text(string key) => _localizer[key].Value;
    }
}
