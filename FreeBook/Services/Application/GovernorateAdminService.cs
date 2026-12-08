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
    /// Use cases for the admin governorates screen: read-model assembly, duplicate-name
    /// guard, create/update split so the controller only binds the form and reports the result.
    /// </summary>
    public sealed class GovernorateAdminService
    {
        private readonly IServiceRepository<GovernorateDto, GovernorateCommand> _governorates;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private readonly IFlashMessageService _flash;

        public GovernorateAdminService(
            IServiceRepository<GovernorateDto, GovernorateCommand> governorates,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _governorates = governorates;
            _localizer = localizer;
            _flash = flash;
        }

        public async Task<GovernorateViewModel> GetPageAsync()
        {
            var result = await _governorates.GetAllAsync();
            return new GovernorateViewModel
            {
                Governorates = result.IsSuccess ? result.Value ?? new List<GovernorateDto>() : new List<GovernorateDto>(),
                NewGovernorate = new NewGovernorate()
            };
        }

        public async Task<Result> DeleteAsync(Guid id)
        {
            var result = await _governorates.DeleteAsync(id);
            if (result.IsSuccess)
                return Result.Success();

            return Result.Failure(result.Error?.Code ?? ErrorCodes.DeleteError, result.Error?.Message ?? "Delete failed");
        }

        public async Task SaveAsync(GovernorateViewModel model)
        {
            var isCreate = string.IsNullOrWhiteSpace(model.NewGovernorate.GovernorateId) || model.NewGovernorate.GovernorateId == Guid.Empty.ToString();

            if (isCreate)
            {
                var findResult = await _governorates.FindByAsync(model.NewGovernorate.Name);
                if (findResult.IsSuccess && findResult.Value != null)
                {
                    _flash.Error(Text("lbNotSave"), Text("lbMsgDuplicateName"));
                    return;
                }

                var command = new GovernorateCommand { Name = model.NewGovernorate.Name };
                var saveResult = await _governorates.SaveAsync(command);

                if (saveResult.IsSuccess)
                    _flash.Success(Text("lbSave"), Text("lbMsgSavedOk"));
                else
                    _flash.Error(Text("lbNotSave"), Text("lbMsgNotSavedOk"));
            }
            else
            {
                var existingResult = await _governorates.FindByIdAsync(Guid.Parse(model.NewGovernorate.GovernorateId));
                if (existingResult.IsSuccess && existingResult.Value is not null)
                {
                    var findResult = await _governorates.FindByAsync(model.NewGovernorate.Name);
                    if (findResult.IsSuccess && findResult.Value != null && findResult.Value.Id != existingResult.Value.Id)
                    {
                        _flash.Error(Text("lbNotSave"), Text("lbMsgDuplicateName"));
                    }
                    else
                    {
                        var command = new GovernorateCommand { Name = model.NewGovernorate.Name };
                        var saveResult = await _governorates.SaveAsync(command, existingResult.Value.Id);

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
