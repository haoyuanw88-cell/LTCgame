ALTER TABLE wallet
 ADD COLUMN pet_ticket SMALLINT NOT NULL DEFAULT 0 CHECK (pet_ticket >= 0),
 ADD COLUMN starter_pet_ticket BOOLEAN NOT NULL DEFAULT FALSE;

INSERT INTO item(item_cd,type_cd,i_name,price,active) VALUES
 ('P_RABBIT','PET','兔子',100,TRUE),
 ('P_DOG','PET','小狗',100,TRUE),
 ('P_CAT','PET','小貓',100,TRUE),
 ('P_SHIBA','PET','柴犬',100,TRUE),
 ('P_PENGUIN','PET','企鵝',100,TRUE),
 ('P_CHICK','PET','小雞',100,TRUE),
 ('P_TURTLE','PET','烏龜',100,TRUE),
 ('P_HAMSTER','PET','倉鼠',100,TRUE),
 ('P_SNOWFERRET','PET','雪貂',100,TRUE),
 ('P_FOX','PET','小狐狸',100,TRUE),
 ('P_PANDA','PET','熊貓',100,TRUE),
 ('P_SHEEP','PET','綿羊',100,TRUE),
 ('P_DEER','PET','小鹿',100,TRUE),
 ('P_RACCOON','PET','浣熊',100,TRUE),
 ('P_DRAGON','PET','小龍',100,TRUE)
ON CONFLICT(item_cd) DO UPDATE SET type_cd='PET',active=TRUE;

CREATE TABLE pet_op (
 p_id CHAR(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
 op_id VARCHAR(64) NOT NULL,
 kind VARCHAR(4) NOT NULL CHECK(kind IN ('DRAW','FEED')),
 pet_i_id BIGINT NOT NULL REFERENCES item(i_id),
 item_i_id BIGINT REFERENCES item(i_id),
 ticket BOOLEAN NOT NULL DEFAULT FALSE,
 create_ts TIMESTAMPTZ(0) NOT NULL DEFAULT NOW(),
 PRIMARY KEY(p_id,op_id)
);

COMMENT ON COLUMN wallet.pet_ticket IS '寵物盲盒免費券數量；例如完成首場遊戲後為1';
COMMENT ON TABLE pet_op IS '寵物操作防重送紀錄；同一玩家同一op_id只執行一次';
