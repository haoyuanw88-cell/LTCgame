ALTER TABLE admin_user ALTER COLUMN role_cd TYPE VARCHAR(32);
ALTER TABLE admin_user DROP CONSTRAINT admin_user_role_check;
ALTER TABLE admin_user ADD CONSTRAINT admin_user_role_check
    CHECK (role_cd IN ('viewer','operator','admin','institution_staff'));
ALTER TABLE admin_user ADD CONSTRAINT admin_user_institution_staff_check
    CHECK (role_cd <> 'institution_staff' OR institution_id IS NOT NULL);

