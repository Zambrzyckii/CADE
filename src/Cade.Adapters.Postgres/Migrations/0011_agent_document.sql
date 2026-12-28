alter table runs add column document text;
alter table runs add constraint runs_document_check check (document is null or document in (
    'kept', 'text_too_large', 'not_text', 'linked', 'too_many_pictures', 'picture_too_large', 'not_a_picture',
    'picture_holds_secret', 'not_stored'));
