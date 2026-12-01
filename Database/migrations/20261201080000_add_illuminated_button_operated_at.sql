-- 押下・解放の最終操作時刻。移行前から残る押下は次の復帰周期で解放する。
ALTER TABLE illuminated_button_state
    ADD COLUMN operated_at TIMESTAMP NOT NULL DEFAULT '-infinity';
