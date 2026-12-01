-- 角型点灯式ボタンの設備定義。実設備はマスター整備時に登録する。
CREATE TYPE illuminated_button_kind AS ENUM ('single', 'split');
CREATE TABLE illuminated_button
(
    name       TEXT PRIMARY KEY,
    station_id TEXT NOT NULL REFERENCES station (id),
    kind       illuminated_button_kind NOT NULL,
    UNIQUE (name, kind)
);
CREATE INDEX illuminated_button_station_id_idx ON illuminated_button (station_id);

-- 動作中の状態。kindは状態型の識別子で、設備定義の種類と一致させる。
CREATE TABLE illuminated_button_state
(
    name         TEXT PRIMARY KEY,
    kind         illuminated_button_kind NOT NULL,
    is_pressed   BOOLEAN NOT NULL DEFAULT false,
    is_lit       BOOLEAN,
    upper_is_lit BOOLEAN,
    lower_is_lit BOOLEAN,
    operated_at  TIMESTAMP NOT NULL, -- 最終操作時刻。登録時は現在時刻の1日前を設定する
    FOREIGN KEY (name, kind) REFERENCES illuminated_button (name, kind),
    CONSTRAINT illuminated_button_state_lamps_check CHECK (
        (kind = 'single' AND is_lit IS NOT NULL AND upper_is_lit IS NULL AND lower_is_lit IS NULL)
        OR (kind = 'split' AND is_lit IS NULL AND upper_is_lit IS NOT NULL AND lower_is_lit IS NOT NULL)
    )
);
