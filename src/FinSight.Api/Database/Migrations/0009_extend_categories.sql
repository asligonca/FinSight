ALTER TABLE categories
    ADD COLUMN color VARCHAR(7) NOT NULL DEFAULT '#757575',
    ADD COLUMN icon VARCHAR(30) NOT NULL DEFAULT 'tag',
    ADD COLUMN updated_at TIMESTAMPTZ,
    ADD CONSTRAINT chk_categories_color CHECK (color COLLATE "C" ~ '^#[0-9A-F]{6}$'),
    ADD CONSTRAINT chk_categories_icon_not_blank CHECK (icon ~ '[^[:space:]]');

-- Creation is the only known historical timestamp for pre-0009 rows.
UPDATE categories SET updated_at = created_at;
ALTER TABLE categories
    ALTER COLUMN updated_at SET DEFAULT now(),
    ALTER COLUMN updated_at SET NOT NULL;

CREATE FUNCTION prepare_category_metadata() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    NEW.color := upper(NEW.color COLLATE "C");
    IF TG_OP = 'UPDATE' THEN
        -- The 0008 first-use marker is not an edit to category metadata.
        IF (NEW.name, NEW.color, NEW.icon, NEW.is_active, NEW.category_type, NEW.user_id)
            IS DISTINCT FROM
           (OLD.name, OLD.color, OLD.icon, OLD.is_active, OLD.category_type, OLD.user_id) THEN
            NEW.updated_at := statement_timestamp();
        ELSE
            NEW.updated_at := OLD.updated_at;
        END IF;
    END IF;
    RETURN NEW;
END;
$$;

-- PostgreSQL runs this after normalize_category in alphabetical order.
CREATE TRIGGER prepare_category_metadata
BEFORE INSERT OR UPDATE ON categories
FOR EACH ROW EXECUTE FUNCTION prepare_category_metadata();
