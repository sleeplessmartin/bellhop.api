CREATE TABLE items (
    id             uuid         PRIMARY KEY,
    name           varchar(100) NOT NULL,
    description    varchar(500) NULL,
    created_at_utc timestamptz  NOT NULL
);

CREATE INDEX ix_items_created_at_utc ON items (created_at_utc);
