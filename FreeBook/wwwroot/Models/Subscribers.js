
$(document).ready(function () {
    $('#tableSubscribers').DataTable({
        "autoWidth": false,
        "responsive": true,
        // Keep the row actions (edit, delete, blacklist) visible on narrow
        // screens instead of letting Responsive collapse the last column.
        "columnDefs": [
            { "targets": 8, "orderable": false, "responsivePriority": 1 },
            { "targets": [0, 1], "responsivePriority": 2 },
            { "targets": [2, 3, 4, 5, 6, 7], "responsivePriority": 3 }
        ]
    });
});

function postDelete(url, id) {
    const form = document.getElementById('deleteForm');
    form.action = url;
    document.getElementById('deleteFormSubscriberId').value = id;
    form.submit();
}

function postBlacklist(id) {
    const form = document.getElementById('blacklistForm');
    form.action = '/Admin/Subscribers/ToggleBlacklist';
    document.getElementById('blacklistFormId').value = id;
    form.submit();
}

function DeleteSubscriber(id) {
    confirmDelete().then((result) => {
        if (result.isConfirmed) {
            postDelete('/Admin/Subscribers/DeleteSubscriber', id);
        }
    })
}

function ToggleBlacklist(id) {
    // Blacklisting is reversible, so it must not claim to be a deletion.
    const message = typeof lbConfirmToggleBlacklist === 'string' ? lbConfirmToggleBlacklist : '';
    confirmAction(message).then((result) => {
        if (result.isConfirmed) {
            postBlacklist(id);
        }
    })
}

Edit = (id, firstName, lastName, nationalId, mobileNumber, hasWhatsApp, email, areaId, governorateId, address, isBlackListed, dateOfBirth, applicationUserId) => {
    clearValidation(document.getElementById('exampleModal'));
    document.getElementById('subscriberModalTitle').innerHTML = lbTitleEditSubscriber;
    document.getElementById('subscriberModalBtnSave').value = bookify.ui.edit;
    document.getElementById('subscriberId').value = id;
    document.getElementById('firstName').value = firstName;
    document.getElementById('lastName').value = lastName;
    document.getElementById('nationalId').value = nationalId;
    document.getElementById('mobileNumber').value = mobileNumber;
    document.getElementById('email').value = email;
    document.getElementById('areaId').value = areaId;
    document.getElementById('governorateId').value = governorateId;
    document.getElementById('address').value = address;
    document.getElementById('hasWhatsApp').checked = (hasWhatsApp === 'true' || hasWhatsApp === 'True');
    document.getElementById('isBlackListed').checked = (isBlackListed === 'true' || isBlackListed === 'True');
    document.getElementById('dateOfBirth').value = dateOfBirth;
    document.getElementById('applicationUserId').value = applicationUserId || '';
}

Rest = () => {
    clearValidation(document.getElementById('exampleModal'));
    document.getElementById('subscriberModalTitle').innerHTML = lbBtnSaveNewSubscriber;
    document.getElementById('subscriberModalBtnSave').value = bookify.ui.save;
    document.getElementById('subscriberId').value = "";
    document.getElementById('firstName').value = "";
    document.getElementById('lastName').value = "";
    document.getElementById('nationalId').value = "";
    document.getElementById('mobileNumber').value = "";
    document.getElementById('email').value = "";
    document.getElementById('areaId').value = "";
    document.getElementById('governorateId').value = "";
    document.getElementById('address').value = "";
    document.getElementById('hasWhatsApp').checked = false;
    document.getElementById('isBlackListed').checked = false;
    document.getElementById('dateOfBirth').value = "";
    document.getElementById('applicationUserId').value = "";
}
