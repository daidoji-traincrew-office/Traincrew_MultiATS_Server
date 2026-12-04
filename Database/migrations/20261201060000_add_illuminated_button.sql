-- 角型点灯式ボタンの共通定義。実設備はマスター整備時に登録する。
CREATE TABLE illuminated_button
(
    name       TEXT PRIMARY KEY,
    station_id TEXT NOT NULL REFERENCES station (id)
);
CREATE INDEX illuminated_button_station_id_idx ON illuminated_button (station_id);

-- 定義はTPT。各nameはマスター側でいずれか一方の子だけを持つ。
CREATE TABLE single_illuminated_button
(
    name TEXT PRIMARY KEY REFERENCES illuminated_button (name)
);
CREATE TABLE split_illuminated_button
(
    name TEXT PRIMARY KEY REFERENCES illuminated_button (name)
);

-- 全種類共通の押下状態。押下・解放・自動復帰はこのテーブルだけを更新する。
CREATE TABLE illuminated_button_state
(
    name        TEXT PRIMARY KEY REFERENCES illuminated_button (name),
    is_pressed  BOOLEAN NOT NULL DEFAULT false,
    operated_at TIMESTAMP NOT NULL -- 登録時は現在時刻の1日前を設定する
);

-- 灯状態は継承せず、対応する種類の定義とnameで1対1にする。
CREATE TABLE single_illuminated_button_lamp_state
(
    name   TEXT PRIMARY KEY REFERENCES single_illuminated_button (name),
    is_lit BOOLEAN NOT NULL
);
CREATE TABLE split_illuminated_button_lamp_state
(
    name         TEXT PRIMARY KEY REFERENCES split_illuminated_button (name),
    upper_is_lit BOOLEAN NOT NULL,
    lower_is_lit BOOLEAN NOT NULL
);
