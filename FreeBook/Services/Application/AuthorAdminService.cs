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
    /// Use cases for the admin authors screen: read-model assembly, duplicate-name
    /// guard, create/update split so the controller only binds the form and reports the result.
    /// </summary>
    public sealed class AuthorAdminService
    {
        private readonly IAuthorRepository _authors;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private readonly IFlashMessageService _flash;

        public AuthorAdminService(
            IAuthorRepository authors,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _authors = authors;
            _localizer = localizer;
            _flash = flash;
        }

        public async Task<AuthorViewModel> GetPageAsync()
        {
            var authorsResult = await _authors.GetAllActiveAsync();
            return new AuthorViewModel
            {
                Authors = authorsResult.IsSuccess ? authorsResult.Value ?? new List<AuthorDto>() : new List<AuthorDto>(),
                NewAuthor = new NewAuthor()
            };
        }

        public async Task<Result> DeleteAsync(Guid id)
        {
            return await _authors.DeleteAsync(id);
        }

        public async Task SaveAsync(AuthorViewModel model, string userId)
        {
            var isCreate = string.IsNullOrWhiteSpace(model.NewAuthor.AuthorId) || model.NewAuthor.AuthorId == Guid.Empty.ToString();

            if (isCreate)
            {
                var findResult = await _authors.FindByNameAsync(model.NewAuthor.Name);
                if (findResult.IsSuccess && findResult.Value != null)
                {
                    _flash.Error(Text("lbNotSave"), Text("lbMsgDuplicateName"));
                    return;
                }

                var command = new AuthorCommand { Name = model.NewAuthor.Name };
                var saveResult = await _authors.SaveAsync(command);

                if (saveResult.IsSuccess)
                    _flash.Success(Text("lbSave"), Text("lbMsgSavedOk"));
                else
                    _flash.Error(Text("lbNotSave"), Text("lbMsgNotSavedOk"));
            }
            else
            {
                var existingAuthorResult = await _authors.FindByIdAsync(Guid.Parse(model.NewAuthor.AuthorId));
                if (existingAuthorResult.IsSuccess && existingAuthorResult.Value is not null)
                {
                    var findResult = await _authors.FindByNameAsync(model.NewAuthor.Name);
                    if (findResult.IsSuccess && findResult.Value != null && findResult.Value.Id != existingAuthorResult.Value.Id)
                    {
                        _flash.Error(Text("lbNotSave"), Text("lbMsgDuplicateName"));
                    }
                    else
                    {
                        var command = new AuthorCommand { Name = model.NewAuthor.Name };
                        var saveResult = await _authors.SaveAsync(command, existingAuthorResult.Value.Id);

                        if (saveResult.IsSuccess)
                            _flash.Success(Text("lbUpdate"), Text("lbMsgUpdatedOk"));
                        else
                            _flash.Error(Text("lbNotUpdate"), Text("lbMsgNotUpdatedOk"));
                    }
                }
            }
        }

        private string Text(string key) => _localizer[key].Value;
    }
}
