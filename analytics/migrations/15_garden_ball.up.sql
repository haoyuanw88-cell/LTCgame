INSERT INTO item(item_cd,type_cd,i_name,price,active)
VALUES('G_BALL','FURN','快樂球',25,TRUE)
ON CONFLICT(item_cd) DO UPDATE SET price=25,active=TRUE,type_cd='FURN';
INSERT INTO furniture(i_id,w,h) SELECT i_id,1,1 FROM item WHERE item_cd='G_BALL'
ON CONFLICT(i_id) DO UPDATE SET w=1,h=1;
