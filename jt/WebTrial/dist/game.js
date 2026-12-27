"use strict";

const duration = 60;
const tileColors = ["blue", "yellow", "teal", "orange", "coral", "lavender"];
const instruction = "從小到大點數字";
const ui = Object.fromEntries(
  ["intro", "play", "end", "start", "replay", "time", "score", "round", "clock",
    "feedback", "board", "end-title", "total", "summary"].map((id) => [id, document.getElementById(id)])
);

let game;
let timer;
let feedbackTimer;

function randomInteger(min, max) {
  return min + Math.floor(Math.random() * (max - min + 1));
}

function updateTime() {
  const secondsLeft = Math.max(0, (game.deadline - performance.now()) / 1000);
  const label = Math.ceil(secondsLeft) + " 秒";
  if (ui.time.textContent !== label) ui.time.textContent = label;
  ui.clock.value = secondsLeft;
  if (secondsLeft === 0) finish();
}

function setFeedback(message, wrong = false) {
  ui.feedback.textContent = message;
  ui.feedback.classList.toggle("error", wrong);
}

function showRound() {
  const count = Math.min(3 + Math.floor((game.round - 1) / 2), 8);
  const numbers = new Set();
  while (numbers.size < count) {
    const useNegative = game.round >= 5 && Math.random() < 0.4;
    numbers.add(useNegative ? randomInteger(-20, -1) : randomInteger(1, 30));
  }
  game.targets = [...numbers].sort((left, right) => left - right);
  game.next = 0;
  ui.round.textContent = game.round;
  ui.board.replaceChildren();

  for (const [index, number] of [...numbers].entries()) {
    const tile = document.createElement("button");
    tile.type = "button";
    tile.className = "tile tile--" + tileColors[(index + game.round - 1) % tileColors.length];
    tile.textContent = number < 0 ? "−" + Math.abs(number) : number;
    tile.addEventListener("click", (event) => chooseNumber(number, tile, event.detail === 0));
    ui.board.append(tile);
  }
}

function chooseNumber(number, tile, fromKeyboard) {
  updateTime();
  if (!game.active || game.waiting || tile.disabled) return;

  if (number === game.targets[game.next]) {
    game.score += 10;
    game.correct++;
    game.next++;
    tile.style.visibility = "hidden";
    tile.disabled = true;
    if (game.next === game.targets.length) {
      game.round++;
      setFeedback("答對了！進入下一關");
      showRound();
    } else {
      setFeedback(instruction);
    }
    if (fromKeyboard) ui.board.querySelector("button:not(:disabled)")?.focus();
  } else {
    game.wrong++;
    game.score = Math.max(0, game.score - 5);
    game.waiting = true;
    tile.classList.add("wrong");
    setFeedback("順序錯了，再找找最小的數字", true);
    feedbackTimer = setTimeout(() => {
      game.waiting = false;
      tile.classList.remove("wrong");
      setFeedback(instruction);
    }, 500);
  }
  ui.score.textContent = game.score;
}

function start() {
  clearInterval(timer);
  clearTimeout(feedbackTimer);
  game = {
    active: true, waiting: false, score: 0, correct: 0, wrong: 0, round: 1,
    deadline: performance.now() + duration * 1000
  };
  ui.intro.hidden = true;
  ui.end.hidden = true;
  ui.play.hidden = false;
  ui.score.textContent = "0";
  setFeedback(instruction);
  showRound();
  updateTime();
  ui.feedback.focus();
  timer = setInterval(updateTime, 150);
}

function finish() {
  if (!game.active) return;
  game.active = false;
  clearInterval(timer);
  clearTimeout(feedbackTimer);
  ui.play.hidden = true;
  ui.end.hidden = false;
  ui.total.textContent = game.score;
  ui.summary.textContent = "完成 " + (game.round - 1) + " 關，答對 " + game.correct + " 次，答錯 " + game.wrong + " 次";
  ui["end-title"].focus();
}

ui.start.addEventListener("click", start);
ui.replay.addEventListener("click", start);
document.addEventListener("visibilitychange", () => {
  if (!document.hidden && game?.active) updateTime();
});
