-- 既存の点灯式ボタンを設備定義と状態に分離し、種類をPostgreSQL enumにする。
-- 旧migrationは変更せず、登録済みのテストデータも状態を保ったまま移行する。
CREATE TYPE illuminated_button_kind AS ENUM ('single', 'split');
ALTER TABLE illuminated_button DROP CONSTRAINT illuminated_button_lamps_check;
ALTER TABLE illuminated_button ALTER COLUMN kind TYPE illuminated_button_kind
    USING (CASE kind WHEN 0 THEN 'single' WHEN 1 THEN 'split' END)::illuminated_button_kind;
ALTER TABLE illuminated_button ADD CONSTRAINT illuminated_button_name_kind_key UNIQUE (name, kind);

-- 動作中の状態。kindは状態型の識別子で、設備定義の種類と一致させる。
CREATE TABLE illuminated_button_state
(
    name         TEXT PRIMARY KEY,
    kind         illuminated_button_kind NOT NULL,
    is_pressed   BOOLEAN NOT NULL DEFAULT false,
    is_lit       BOOLEAN,
    upper_is_lit BOOLEAN,
    lower_is_lit BOOLEAN,
    FOREIGN KEY (name, kind) REFERENCES illuminated_button (name, kind),
    CONSTRAINT illuminated_button_state_lamps_check CHECK (
        (kind = 'single' AND is_lit IS NOT NULL AND upper_is_lit IS NULL AND lower_is_lit IS NULL)
        OR (kind = 'split' AND is_lit IS NULL AND upper_is_lit IS NOT NULL AND lower_is_lit IS NOT NULL)
    )
);

INSERT INTO illuminated_button_state (name, kind, is_pressed, is_lit, upper_is_lit, lower_is_lit)
SELECT name, kind, is_pressed, is_lit, upper_is_lit, lower_is_lit FROM illuminated_button;

ALTER TABLE illuminated_button
    DROP COLUMN is_pressed,
    DROP COLUMN is_lit,
    DROP COLUMN upper_is_lit,
    DROP COLUMN lower_is_lit;
