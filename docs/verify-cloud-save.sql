-- Run only on restored verification database. All fixture changes roll back.
BEGIN;
DO $$
DECLARE p CHAR(7); i BIGINT;
BEGIN
 IF (SELECT count(*) FROM player) <> 9 OR (SELECT count(*) FROM game_session) <> 93 OR (SELECT count(*) FROM coin_tx) <> 46 THEN
  RAISE EXCEPTION 'Restored baseline row counts changed';
 END IF;
 INSERT INTO player(auth_uid,p_name) VALUES(repeat('f',64),'migration verification') RETURNING p_id INTO p;
 INSERT INTO wallet(p_id) VALUES(p);
 INSERT INTO item(item_cd,type_cd,i_name,price) VALUES('VERIFY_CHAIR','FURN','verification chair',10) RETURNING i_id INTO i;
 INSERT INTO inventory(p_id,i_id,qty) VALUES(p,i,2);
 INSERT INTO furniture(i_id,w,h) VALUES(i,2,1);
 INSERT INTO placement(id,p_id,i_id,x,y) VALUES('11111111-1111-4111-8111-111111111111',p,i,0,0);
 BEGIN
  INSERT INTO placement(id,p_id,i_id,x,y,rot) VALUES('22222222-2222-4222-8222-222222222222',p,i,1,1,4);
  RAISE EXCEPTION 'rotation constraint absent';
 EXCEPTION WHEN check_violation THEN NULL;
 END;
 INSERT INTO game_session(s_id,p_id,game_cd,done_dt,dur_ms) VALUES('S99999999',p,'STP',CURRENT_DATE,1000);
 INSERT INTO trial_test(s_id,q_no,rt_ms) VALUES('S99999999',1,200);
 IF NOT EXISTS(SELECT 1 FROM trial WHERE s_id='S99999999' AND q_no=1) THEN RAISE EXCEPTION 'trial compatibility failed';END IF;
 INSERT INTO metric(s_id,dmn_cd,metric_cd,m_val,valid_yn) VALUES('S99999999','ATT','TPI',80,TRUE);
 IF NOT EXISTS(SELECT 1 FROM metric WHERE s_id='S99999999' AND calc_ver='legacy') THEN RAISE EXCEPTION 'old-client default failed';END IF;
 INSERT INTO coin_tx(p_id,amt,src_cd,op_id) VALUES(p,10,'ADJ','verify-long-operation-1234567890');
 BEGIN
  INSERT INTO coin_tx(p_id,amt,src_cd,op_id) VALUES(p,10,'ADJ','verify-long-operation-1234567890');
  RAISE EXCEPTION 'idempotency constraint absent';
 EXCEPTION WHEN unique_violation THEN NULL;
 END;
END $$;
ROLLBACK;
